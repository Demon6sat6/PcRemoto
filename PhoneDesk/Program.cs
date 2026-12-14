using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

const int Port = 5182;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls($"http://0.0.0.0:{Port}");
var pairing = new PairingState();
var peers = new PeerHub();
var app = builder.Build();

app.Use(async (context, next) =>
{
    var address = context.Connection.RemoteIpAddress;
    if (address is null || !NetworkGuard.IsLocal(address))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    await next();
});

app.UseWebSockets();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/pairing", (HttpContext context) =>
{
    if (!IPAddress.IsLoopback(context.Connection.RemoteIpAddress!))
    {
        return Results.Forbid();
    }

    var address = NetworkGuard.GetLocalAddress();
    return Results.Ok(new
    {
        code = pairing.Code,
        phoneUrl = address is null ? null : $"http://{address}:{Port}/phone.html",
        hostAddress = address?.ToString()
    });
});

app.MapGet("/api/displays", (HttpContext context) =>
{
    if (!IPAddress.IsLoopback(context.Connection.RemoteIpAddress!))
    {
        return Results.Forbid();
    }

    return Results.Ok(DisplayManager.GetDisplays());
});

app.MapGet("/signal", async (HttpContext context) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    using var first = await SocketJson.ReceiveAsync(socket, context.RequestAborted);
    if (first is null || first.RootElement.GetPropertyOrDefault("type") != "join")
    {
        await SocketJson.CloseAsync(socket, WebSocketCloseStatus.PolicyViolation, "Join required");
        return;
    }

    var role = first.RootElement.GetPropertyOrDefault("role");
    var code = first.RootElement.GetPropertyOrDefault("code");
    if (role is not ("host" or "phone") || !pairing.IsValid(code, context.Connection.RemoteIpAddress!))
    {
        await SocketJson.CloseAsync(socket, WebSocketCloseStatus.PolicyViolation, "Pairing failed");
        return;
    }

    var peer = new Peer(socket, role);
    if (!peers.TryAttach(peer, out var other))
    {
        await SocketJson.CloseAsync(socket, WebSocketCloseStatus.PolicyViolation, "A peer is already connected");
        return;
    }

    await peer.SendAsync("{\"type\":\"joined\"}", context.RequestAborted);
    if (other is not null)
    {
        await other.SendAsync("{\"type\":\"peer-ready\"}", context.RequestAborted);
        await peer.SendAsync("{\"type\":\"peer-ready\"}", context.RequestAborted);
    }

    try
    {
        while (socket.State == WebSocketState.Open)
        {
            var message = await SocketJson.ReceiveRawAsync(socket, context.RequestAborted);
            if (message is null)
            {
                break;
            }

            var target = peers.Other(peer);
            if (target is not null && SocketJson.IsSignalMessage(message))
            {
                await target.SendAsync(message, context.RequestAborted);
            }
        }
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
    }
    catch (WebSocketException)
    {
    }
    finally
    {
        var remaining = peers.Detach(peer);
        if (remaining is not null && remaining.Socket.State == WebSocketState.Open)
        {
            await remaining.SendAsync("{\"type\":\"peer-left\"}", CancellationToken.None);
        }
    }
});

app.MapGet("/input", async (HttpContext context) =>
{
    if (!IPAddress.IsLoopback(context.Connection.RemoteIpAddress!)
        || context.Request.Headers.Origin != $"http://localhost:{Port}"
        || !context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    using var auth = await SocketJson.ReceiveAsync(socket, context.RequestAborted);
    if (auth is null || auth.RootElement.GetPropertyOrDefault("type") != "auth"
        || !CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(auth.RootElement.GetPropertyOrDefault("code")),
            Encoding.UTF8.GetBytes(pairing.Code)))
    {
        await SocketJson.CloseAsync(socket, WebSocketCloseStatus.PolicyViolation, "Authentication failed");
        return;
    }

    try
    {
        while (socket.State == WebSocketState.Open)
        {
            using var message = await SocketJson.ReceiveAsync(socket, context.RequestAborted);
            if (message is null)
            {
                break;
            }

            NativeInput.Apply(message);
        }
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
    }
    catch (WebSocketException)
    {
    }
    finally
    {
        NativeInput.ReleaseAll();
    }
});

app.Run();

internal sealed class PairingState
{
    private readonly object _sync = new();
    private readonly Dictionary<string, (int Failures, DateTime LockoutUntil)> _failures = new();

    public string Code { get; } = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

    public bool IsValid(string candidate, IPAddress address)
    {
        var key = address.ToString();
        lock (_sync)
        {
            if (_failures.TryGetValue(key, out var state) && state.LockoutUntil > DateTime.UtcNow)
            {
                return false;
            }

            if (CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(Code)))
            {
                _failures.Remove(key);
                return true;
            }

            var failures = state.Failures + 1;
            _failures[key] = failures >= 8
                ? (0, DateTime.UtcNow.AddMinutes(1))
                : (failures, DateTime.MinValue);
            return false;
        }
    }
}

internal sealed class Peer(WebSocket socket, string role)
{
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    public WebSocket Socket { get; } = socket;
    public string Role { get; } = role;

    public async Task SendAsync(string message, CancellationToken cancellationToken)
    {
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            if (Socket.State == WebSocketState.Open)
            {
                await Socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, cancellationToken);
            }
        }
        finally
        {
            _sendLock.Release();
        }
    }
}

internal sealed class PeerHub
{
    private readonly object _sync = new();
    private Peer? _host;
    private Peer? _phone;

    public bool TryAttach(Peer peer, out Peer? other)
    {
        lock (_sync)
        {
            if (peer.Role == "host")
            {
                if (_host is not null)
                {
                    other = null;
                    return false;
                }

                _host = peer;
                other = _phone;
                return true;
            }

            if (_phone is not null)
            {
                other = null;
                return false;
            }

            _phone = peer;
            other = _host;
            return true;
        }
    }

    public Peer? Other(Peer peer)
    {
        lock (_sync)
        {
            return ReferenceEquals(peer, _host) ? _phone : _host;
        }
    }

    public Peer? Detach(Peer peer)
    {
        lock (_sync)
        {
            if (ReferenceEquals(peer, _host))
            {
                _host = null;
                return _phone;
            }

            if (ReferenceEquals(peer, _phone))
            {
                _phone = null;
                return _host;
            }

            return null;
        }
    }
}

internal static class SocketJson
{
    private const int MaxMessageBytes = 64 * 1024;

    public static async Task<JsonDocument?> ReceiveAsync(WebSocket socket, CancellationToken token)
    {
        var raw = await ReceiveRawAsync(socket, token);
        return raw is null ? null : JsonDocument.Parse(raw);
    }

    public static async Task<string?> ReceiveRawAsync(WebSocket socket, CancellationToken token)
    {
        var buffer = new byte[4096];
        using var output = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, token);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            if (result.MessageType != WebSocketMessageType.Text || output.Length + result.Count > MaxMessageBytes)
            {
                await CloseAsync(socket, WebSocketCloseStatus.MessageTooBig, "Invalid message");
                return null;
            }

            output.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        return Encoding.UTF8.GetString(output.ToArray());
    }

    public static bool IsSignalMessage(string message)
    {
        try
        {
            using var json = JsonDocument.Parse(message);
            return json.RootElement.GetPropertyOrDefault("type") is "offer" or "answer" or "candidate";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static async Task CloseAsync(WebSocket socket, WebSocketCloseStatus status, string reason)
    {
        if (socket.State == WebSocketState.Open)
        {
            await socket.CloseAsync(status, reason, CancellationToken.None);
        }
    }
}

internal static class JsonExtensions
{
    public static string GetPropertyOrDefault(this JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }
}

internal static class NetworkGuard
{
    public static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                || (bytes[0] == 192 && bytes[1] == 168);
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            && (bytes[0] & 0xFE) == 0xFC;
    }

    public static IPAddress? GetLocalAddress()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(item => item.OperationalStatus == OperationalStatus.Up
                && item.GetIPProperties().GatewayAddresses.Any(gateway =>
                    gateway.Address.AddressFamily == AddressFamily.InterNetwork
                    && !gateway.Address.Equals(IPAddress.Any)))
            .SelectMany(item => item.GetIPProperties().UnicastAddresses)
            .Select(item => item.Address)
            .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork
                && !IPAddress.IsLoopback(address)
                && IsLocal(address));
    }
}

internal static class NativeInput
{
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private const uint MouseRightDown = 0x0008;
    private const uint MouseRightUp = 0x0010;
    private const uint MouseMiddleDown = 0x0020;
    private const uint MouseMiddleUp = 0x0040;
    private const uint MouseWheel = 0x0800;
    private const uint KeyUp = 0x0002;
    private const uint KeyUnicode = 0x0004;
    private static readonly object PressedSync = new();
    private static readonly HashSet<string> Pressed = new(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, byte> VirtualKeys = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
    {
        ["Backspace"] = 0x08, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["Shift"] = 0x10,
        ["Control"] = 0x11, ["Alt"] = 0x12, ["Escape"] = 0x1B, ["Space"] = 0x20,
        ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
        ["ArrowLeft"] = 0x25, ["ArrowUp"] = 0x26, ["ArrowRight"] = 0x27, ["ArrowDown"] = 0x28,
        ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["F1"] = 0x70, ["F2"] = 0x71,
        ["F3"] = 0x72, ["F4"] = 0x73, ["F5"] = 0x74, ["F6"] = 0x75
    };

    public static void Apply(JsonDocument document)
    {
        var root = document.RootElement;
        var type = root.GetPropertyOrDefault("type");
        switch (type)
        {
            case "move":
                Move(Number(root, "x"), Number(root, "y"), root.GetPropertyOrDefault("display"));
                break;
            case "button":
                Button(root.GetPropertyOrDefault("button"), root.TryGetProperty("down", out var down) && down.ValueKind == JsonValueKind.True);
                break;
            case "wheel":
                Wheel((int)Math.Clamp(Number(root, "delta"), -120, 120));
                break;
            case "text":
                SendText(root.GetPropertyOrDefault("value"));
                break;
            case "key":
                Key(root.GetPropertyOrDefault("key"), root.TryGetProperty("down", out var keyDown) && keyDown.ValueKind == JsonValueKind.True);
                break;
        }
    }

    private static double Number(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var value) && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number
            : 0;
    }

    private static void Move(double x, double y, string displayId)
    {
        if (!string.IsNullOrEmpty(displayId))
        {
            var display = DisplayManager.GetDisplays()
                .FirstOrDefault(item => string.Equals(item.Id, displayId, StringComparison.OrdinalIgnoreCase));
            if (display is null)
            {
                return;
            }

            SetCursorPos(
                display.X + (int)Math.Round(Math.Clamp(x, 0, 1) * (display.Width - 1)),
                display.Y + (int)Math.Round(Math.Clamp(y, 0, 1) * (display.Height - 1)));
            return;
        }

        var width = GetSystemMetrics(0);
        var height = GetSystemMetrics(1);
        if (width > 0 && height > 0)
        {
            SetCursorPos((int)Math.Round(Math.Clamp(x, 0, 1) * (width - 1)), (int)Math.Round(Math.Clamp(y, 0, 1) * (height - 1)));
        }
    }

    private static void Button(string button, bool down)
    {
        var normalized = button.ToLowerInvariant();
        var flags = normalized switch
        {
            "right" => down ? MouseRightDown : MouseRightUp,
            "middle" => down ? MouseMiddleDown : MouseMiddleUp,
            _ => down ? MouseLeftDown : MouseLeftUp
        };
        lock (PressedSync)
        {
            if (down) Pressed.Add($"button:{normalized}");
            else Pressed.Remove($"button:{normalized}");
        }
        mouse_event(flags, 0, 0, 0, UIntPtr.Zero);
    }

    private static void Wheel(int delta)
    {
        if (delta != 0)
        {
            mouse_event(MouseWheel, 0, 0, unchecked((uint)(delta * -1)), UIntPtr.Zero);
        }
    }

    private static void SendText(string value)
    {
        foreach (var character in value.Take(256))
        {
            SendKeyboardInput(0, character, KeyUnicode);
            SendKeyboardInput(0, character, KeyUnicode | KeyUp);
        }
    }

    private static void Key(string key, bool down)
    {
        if (VirtualKeys.TryGetValue(key, out var code))
        {
            lock (PressedSync)
            {
                if (down) Pressed.Add($"key:{key}");
                else Pressed.Remove($"key:{key}");
            }
            SendKeyboardInput(code, 0, down ? 0 : KeyUp);
        }
    }

    public static void ReleaseAll()
    {
        string[] pressed;
        lock (PressedSync)
        {
            pressed = Pressed.ToArray();
            Pressed.Clear();
        }

        foreach (var item in pressed)
        {
            if (item.StartsWith("button:", StringComparison.Ordinal))
            {
                Button(item["button:".Length..], false);
            }
            else if (item.StartsWith("key:", StringComparison.Ordinal)
                && VirtualKeys.TryGetValue(item["key:".Length..], out var code))
            {
                SendKeyboardInput(code, 0, KeyUp);
            }
        }
    }

    private static void SendKeyboardInput(ushort virtualKey, ushort scanCode, uint flags)
    {
        var inputs = new[]
        {
            new NativeInputRecord
            {
                Type = 1,
                Data = new NativeInputUnion
                {
                    Keyboard = new NativeKeyboardInput
                    {
                        VirtualKey = virtualKey,
                        ScanCode = scanCode,
                        Flags = flags
                    }
                }
            }
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInputRecord>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInputRecord
    {
        public uint Type;
        public NativeInputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct NativeInputUnion
    {
        [FieldOffset(0)]
        public NativeMouseInput Mouse;
        [FieldOffset(0)]
        public NativeKeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeKeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, NativeInputRecord[] inputs, int size);
}
