const statusLabel = document.getElementById("phoneStatus");
const connectCard = document.getElementById("connectCard");
const remoteView = document.getElementById("remoteView");
const pairInput = document.getElementById("pairInput");
const connectButton = document.getElementById("connectButton");
const video = document.getElementById("remoteVideo");
const keyboardToggle = document.getElementById("keyboardToggle");
const textInput = document.getElementById("textInput");
let socket;
let peer;
let controls;

function socketUrl(path) {
  return `${location.protocol === "https:" ? "wss:" : "ws:"}//${location.host}${path}`;
}

function sendSignal(message) {
  if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(message));
}

function sendControl(message) {
  if (controls?.readyState === "open") controls.send(JSON.stringify(message));
}

async function connect() {
  const code = pairInput.value.trim();
  if (!/^\d{6}$/.test(code)) {
    statusLabel.textContent = "Escribe el código de 6 dígitos";
    return;
  }

  connectButton.disabled = true;
  statusLabel.textContent = "Conectando…";
  peer = new RTCPeerConnection({ iceServers: [] });
  peer.addTransceiver("video", { direction: "recvonly" });
  peer.ontrack = event => {
    video.srcObject = event.streams[0];
    connectCard.classList.add("hidden");
    remoteView.classList.remove("hidden");
    keyboardToggle.disabled = false;
    textInput.disabled = false;
    document.getElementById("textSend").disabled = false;
    statusLabel.textContent = "Conectado · el control requiere permiso en el PC";
  };
  peer.onicecandidate = event => {
    if (event.candidate) sendSignal({ type: "candidate", candidate: event.candidate });
  };
  peer.onconnectionstatechange = () => {
    if (peer.connectionState === "disconnected" || peer.connectionState === "failed") {
      statusLabel.textContent = "Conexión interrumpida";
    }
  };
  controls = peer.createDataChannel("controls");
  controls.onopen = () => { statusLabel.textContent = "Conectado · comprobando permiso del PC"; };
  controls.onmessage = event => {
    const message = JSON.parse(event.data);
    if (message.type === "permission") {
      statusLabel.textContent = message.enabled
        ? "Control autorizado por el PC"
        : "Video conectado · esperando permiso del PC";
    }
  };
  controls.onclose = () => { statusLabel.textContent = "El canal de control se cerró"; };

  socket = new WebSocket(socketUrl("/signal"));
  socket.addEventListener("open", () => socket.send(JSON.stringify({ type: "join", role: "phone", code })), { once: true });
  socket.onmessage = async event => {
    const message = JSON.parse(event.data);
    if (message.type === "joined") statusLabel.textContent = "Emparejado · esperando el PC";
    if (message.type === "peer-ready") {
      const offer = await peer.createOffer();
      await peer.setLocalDescription(offer);
      sendSignal({ type: "offer", description: peer.localDescription });
    }
    if (message.type === "answer") await peer.setRemoteDescription(message.description);
    if (message.type === "candidate") {
      try { await peer.addIceCandidate(message.candidate); } catch (error) { console.error(error); }
    }
    if (message.type === "peer-left") statusLabel.textContent = "El PC se desconectó";
  };
  socket.onerror = () => { statusLabel.textContent = "No se pudo conectar; revisa la red y el código"; };
  socket.onclose = () => {
    connectButton.disabled = false;
    if (!video.srcObject) statusLabel.textContent = "Desconectado";
  };
}

function videoPoint(event) {
  const rect = video.getBoundingClientRect();
  const scale = Math.min(rect.width / video.videoWidth, rect.height / video.videoHeight);
  const width = video.videoWidth * scale;
  const height = video.videoHeight * scale;
  const left = rect.left + (rect.width - width) / 2;
  const top = rect.top + (rect.height - height) / 2;
  return {
    x: Math.max(0, Math.min(1, (event.clientX - left) / width)),
    y: Math.max(0, Math.min(1, (event.clientY - top) / height))
  };
}

video.addEventListener("pointerdown", event => {
  if (!video.videoWidth) return;
  event.preventDefault();
  video.setPointerCapture(event.pointerId);
  const point = videoPoint(event);
  sendControl({ type: "move", ...point });
  sendControl({ type: "button", button: "left", down: true });
});
video.addEventListener("pointermove", event => {
  if (!video.hasPointerCapture(event.pointerId)) return;
  sendControl({ type: "move", ...videoPoint(event) });
});
video.addEventListener("pointerup", event => {
  if (!video.videoWidth) return;
  sendControl({ type: "move", ...videoPoint(event) });
  sendControl({ type: "button", button: "left", down: false });
});
video.addEventListener("pointercancel", () => sendControl({ type: "button", button: "left", down: false }));
video.addEventListener("wheel", event => {
  event.preventDefault();
  sendControl({ type: "wheel", delta: Math.sign(event.deltaY) * 120 });
}, { passive: false });

document.getElementById("rightClick").addEventListener("click", () => {
  sendControl({ type: "button", button: "right", down: true });
  sendControl({ type: "button", button: "right", down: false });
});
document.getElementById("escapeKey").addEventListener("click", () => {
  sendControl({ type: "key", key: "Escape", down: true });
  sendControl({ type: "key", key: "Escape", down: false });
});

for (const button of document.querySelectorAll(".key")) {
  const key = button.dataset.key;
  button.addEventListener("pointerdown", event => {
    event.preventDefault();
    sendControl({ type: "key", key, down: true });
  });
  for (const eventName of ["pointerup", "pointercancel", "pointerleave"]) {
    button.addEventListener(eventName, () => sendControl({ type: "key", key, down: false }));
  }
}

function submitText() {
  const value = textInput.value;
  if (value) sendControl({ type: "text", value });
  textInput.value = "";
}
textInput.addEventListener("keydown", event => {
  if (event.key === "Enter") {
    event.preventDefault();
    submitText();
  } else if (event.key === "Backspace" && !textInput.value) {
    event.preventDefault();
    sendControl({ type: "key", key: "Backspace", down: true });
    sendControl({ type: "key", key: "Backspace", down: false });
  }
});

keyboardToggle.addEventListener("click", () => {
  textInput.focus();
  textInput.scrollIntoView({ block: "nearest" });
});
document.getElementById("textSend").addEventListener("click", submitText);
connectButton.addEventListener("click", connect);
pairInput.addEventListener("keydown", event => {
  if (event.key === "Enter") connect();
});
