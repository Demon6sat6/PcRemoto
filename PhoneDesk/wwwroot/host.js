const statusLabel = document.getElementById("connectionStatus");
const shareButton = document.getElementById("shareButton");
const stopButton = document.getElementById("stopButton");
const controlButton = document.getElementById("controlButton");
const preview = document.getElementById("preview");
const displayTarget = document.getElementById("displayTarget");
const displayHelp = document.getElementById("displayHelp");
let pairingCode = "";
let screenStream;
let signalSocket;
let inputSocket;
let peer;
let controlChannel;
let controlEnabled = false;

async function loadPairing() {
  const response = await fetch("/api/pairing");
  if (!response.ok) throw new Error("Abre esta página en el PC usando http://localhost:5182/host.html.");
  const data = await response.json();
  pairingCode = data.code;
  document.getElementById("pairCode").textContent = data.code;
  document.getElementById("phoneUrl").textContent = data.phoneUrl ?? "No se detectó una dirección Wi‑Fi.";
}

async function loadDisplays() {
  const response = await fetch("/api/displays");
  if (!response.ok) throw new Error("No se pudieron detectar las pantallas de Windows.");

  const displays = await response.json();
  displayTarget.replaceChildren();
  for (const [index, display] of displays.entries()) {
    const option = document.createElement("option");
    option.value = display.id;
    option.textContent = `Pantalla ${index + 1} · ${display.isPrimary ? "principal" : "extendida"} · ${display.width} × ${display.height} (${display.id})`;
    displayTarget.append(option);
  }

  if (displays.length === 0) {
    displayTarget.disabled = true;
    displayHelp.textContent = "Windows no informa pantallas activas.";
    return;
  }

  const preferred = displays.find(display => !display.isPrimary) ?? displays[0];
  displayTarget.value = preferred.id;
  displayTarget.disabled = displays.length < 2;
  displayHelp.textContent = displays.length < 2
    ? "Solo hay una pantalla activa. Para extender el escritorio al teléfono, instala un driver de pantalla virtual, añade una pantalla y recarga esta página."
    : "Elige la pantalla virtual y selecciona esa misma pantalla cuando Windows pregunte qué compartir.";
}

function socketUrl(path) {
  return `${location.protocol === "https:" ? "wss:" : "ws:"}//${location.host}${path}`;
}

async function startSharing() {
  shareButton.disabled = true;
  try {
    screenStream = await navigator.mediaDevices.getDisplayMedia({ video: { frameRate: { ideal: 20, max: 30 } }, audio: false });
    preview.srcObject = screenStream;
    screenStream.getVideoTracks()[0].addEventListener("ended", stopSharing, { once: true });

    peer = new RTCPeerConnection({ iceServers: [] });
    for (const track of screenStream.getTracks()) peer.addTrack(track, screenStream);
    peer.onicecandidate = event => {
      if (event.candidate) sendSignal({ type: "candidate", candidate: event.candidate });
    };
    peer.ondatachannel = event => {
      const channel = event.channel;
      controlChannel = channel;
      channel.onopen = () => {
        channel.send(JSON.stringify({ type: "permission", enabled: controlEnabled }));
      };
      channel.onmessage = message => {
        if (controlEnabled && inputSocket?.readyState === WebSocket.OPEN) {
          const controlMessage = JSON.parse(message.data);
          if (controlMessage.type === "move") {
            controlMessage.display = displayTarget.value;
          }
          inputSocket.send(JSON.stringify(controlMessage));
        }
      };
      channel.onclose = () => setControl(false);
    };
    peer.onconnectionstatechange = () => {
      if (peer.connectionState === "connected") {
        statusLabel.textContent = "Teléfono conectado";
        controlButton.disabled = false;
      } else if (peer.connectionState === "disconnected" || peer.connectionState === "failed") {
        statusLabel.textContent = "Conexión interrumpida";
        setControl(false);
      }
    };

    inputSocket = new WebSocket(socketUrl("/input"));
    inputSocket.addEventListener("open", () => inputSocket.send(JSON.stringify({ type: "auth", code: pairingCode })), { once: true });
    inputSocket.addEventListener("close", () => {
      if (screenStream) statusLabel.textContent = "Canal de control no disponible";
      setControl(false);
    });

    signalSocket = new WebSocket(socketUrl("/signal"));
    signalSocket.addEventListener("open", () => signalSocket.send(JSON.stringify({ type: "join", role: "host", code: pairingCode })), { once: true });
    signalSocket.onmessage = async event => {
      const message = JSON.parse(event.data);
      if (message.type === "peer-ready") statusLabel.textContent = "Teléfono emparejado; esperando video…";
      if (message.type === "peer-left") {
        statusLabel.textContent = "Sin teléfono conectado";
        setControl(false);
      }
      if (message.type === "offer") {
        await peer.setRemoteDescription(message.description);
        const answer = await peer.createAnswer();
        await peer.setLocalDescription(answer);
        sendSignal({ type: "answer", description: peer.localDescription });
      }
      if (message.type === "candidate") {
        try { await peer.addIceCandidate(message.candidate); } catch (error) { console.error(error); }
      }
    };
    signalSocket.onclose = () => {
      if (screenStream) statusLabel.textContent = "Se perdió la señalización";
    };

    stopButton.disabled = false;
    statusLabel.textContent = "Pantalla compartida; espera la conexión del teléfono";
  } catch (error) {
    shareButton.disabled = false;
    statusLabel.textContent = error.message || "No se pudo compartir la pantalla";
  }
}

function sendSignal(message) {
  if (signalSocket?.readyState === WebSocket.OPEN) signalSocket.send(JSON.stringify(message));
}

function setControl(enabled) {
  controlEnabled = enabled;
  controlButton.textContent = enabled ? "Desactivar control" : "Control desactivado";
  controlButton.classList.toggle("primary", enabled);
  controlButton.classList.toggle("secondary", !enabled);
  if (controlChannel?.readyState === "open") {
    controlChannel.send(JSON.stringify({ type: "permission", enabled }));
  }
}

function stopSharing() {
  setControl(false);
  controlButton.disabled = true;
  for (const socket of [signalSocket, inputSocket]) {
    if (socket && socket.readyState < WebSocket.CLOSING) socket.close();
  }
  peer?.close();
  peer = undefined;
  controlChannel = undefined;
  screenStream?.getTracks().forEach(track => track.stop());
  screenStream = undefined;
  preview.srcObject = null;
  shareButton.disabled = false;
  stopButton.disabled = true;
  statusLabel.textContent = "Sin teléfono conectado";
}

controlButton.addEventListener("click", () => setControl(!controlEnabled));
shareButton.addEventListener("click", startSharing);
stopButton.addEventListener("click", stopSharing);

loadPairing().catch(error => {
  document.getElementById("phoneUrl").textContent = error.message;
  statusLabel.textContent = "No se pudo iniciar";
});
loadDisplays().catch(error => {
  displayTarget.disabled = true;
  displayHelp.textContent = error.message;
});
