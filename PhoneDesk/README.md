# PhoneDesk

Prototipo para compartir la pantalla principal de Windows con un teléfono Android o iPhone en la misma red local.

## Iniciar

1. Instala el SDK de .NET 9 en Windows.
2. Desde esta carpeta ejecuta `start.bat` (o `dotnet run --no-launch-profile`).
3. En el PC abre `http://localhost:5182/host.html`.
4. En el celular abre la dirección Wi-Fi y escribe el código que aparece en el PC.
5. En el PC pulsa **Compartir pantalla** y selecciona la pantalla principal completa.
6. El control remoto solo se activa al habilitar el permiso desde el botón en el PC.

El navegador del PC debe permitir compartir pantalla. Usa Chrome o Edge actualizado si el navegador predeterminado no ofrece esa función.

## App Android

El proyecto instalable está en `PhoneDeskAndroid`. Para generar el APK de prueba ejecuta `gradle assembleDebug` dentro de esa carpeta. El archivo queda en `app/build/outputs/apk/debug/app-debug.apk`.

Instala el APK en Android, abre PhoneDesk, copia la dirección mostrada en la página del PC y pulsa **Conectar**. La app incluye un icono propio. iPhone no instala APK; allí se usa el navegador móvil.

## Alcance y seguridad

- Solo admite una conexión de teléfono y acepta conexiones desde direcciones IP privadas.
- El video y el canal de control usan WebRTC, que cifra el tráfico entre navegadores.
- El emparejamiento y la señalización inicial usan HTTP/WebSocket sin TLS. Este prototipo es solo para una red privada de confianza; no uses Wi-Fi público, no abras el puerto 5182 en el router y no lo expongas a Internet.
- El control afecta la pantalla principal y no implementa escritorio extendido, audio, USB ni el modo No molestar.
- Cerrar `dotnet run` termina el servidor. El código de emparejamiento cambia al reiniciar.
