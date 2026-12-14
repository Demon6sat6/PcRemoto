# PcRemoto

PhoneDesk streams a selected Windows display to a phone over a trusted local network and routes touch input back to that display.

## Windows host

1. Install the .NET 9 SDK.
2. Run `PhoneDesk\start.bat`.
3. On the PC, open `http://localhost:5182/host.html`.
4. Install the signed [Virtual Display Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/latest), add a virtual display, and set Windows to extend the desktop to it.
5. In PhoneDesk, select that display. When Windows asks what to share, choose the same display.
6. On the phone, open the local address displayed by PhoneDesk and enter the pairing code.
7. Enable remote control in the PC panel.

Keep the PC and phone on the same trusted private network. The pairing/signaling endpoint uses HTTP without TLS; do not use public Wi-Fi, forward port 5182, or expose the app to the Internet.
The virtual display driver is a separate Windows component and requires administrator approval; PhoneDesk does not install it. Reload the PC panel after adding or changing displays.

## Android app

The Android Studio project is in `PhoneDeskAndroid`. Open that folder in Android Studio or build the debug APK with Gradle. A ready-to-install debug APK is included as `PhoneDesk.apk`.

iPhones use the browser and cannot install Android APKs. The phone displays the selected virtual monitor; USB, audio, and Do Not Disturb controls are not supported.
