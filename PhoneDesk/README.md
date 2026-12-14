# PhoneDesk

Prototipo para transmitir una pantalla de Windows a un teléfono Android o iPhone y enviar allí el control táctil, en una red local.

## Iniciar

1. Instala el SDK de .NET 9 en Windows.
2. Desde esta carpeta ejecuta `start.bat` (o `dotnet run --no-launch-profile`).
3. En el PC abre `http://localhost:5182/host.html`.
4. Instala el [Virtual Display Driver firmado](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/latest), añade una pantalla virtual y configura Windows para extender el escritorio.
5. En PhoneDesk selecciona esa pantalla. Cuando Windows pregunte qué compartir, elige la misma pantalla.
6. En el celular abre la dirección Wi-Fi y escribe el código que aparece en el PC.
7. Habilita el control desde el botón en el PC.

El navegador del PC debe permitir compartir pantalla. Usa Chrome o Edge actualizado si el navegador predeterminado no ofrece esa función.
El driver de pantalla virtual es un componente independiente, requiere permisos de administrador y PhoneDesk no lo instala. Recarga el panel del PC después de añadir o cambiar pantallas.

## App Android

El proyecto instalable está en `PhoneDeskAndroid`. Para generar el APK de prueba ejecuta `gradle assembleDebug` dentro de esa carpeta. El archivo queda en `app/build/outputs/apk/debug/app-debug.apk`.

Instala el APK en Android, abre PhoneDesk, copia la dirección mostrada en la página del PC y pulsa **Conectar**. La app incluye un icono propio. iPhone no instala APK; allí se usa el navegador móvil.

## Alcance y seguridad

- Solo admite una conexión de teléfono y acepta conexiones desde direcciones IP privadas.
- El video y el canal de control usan WebRTC, que cifra el tráfico entre navegadores.
- El emparejamiento y la señalización inicial usan HTTP/WebSocket sin TLS. Este prototipo es solo para una red privada de confianza; no uses Wi-Fi público, no abras el puerto 5182 en el router y no lo expongas a Internet.
- El toque se dirige a la pantalla seleccionada. El escritorio extendido requiere que el driver virtual esté instalado y activo.
- No implementa audio, USB ni el modo No molestar.
- Cerrar `dotnet run` termina el servidor. El código de emparejamiento cambia al reiniciar.
