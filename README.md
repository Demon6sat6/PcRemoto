# PcRemoto

PhoneDesk lets an Android phone or iPhone view and control a Windows PC over a trusted local network.

## Windows host

1. Install the .NET 9 SDK.
2. Run `PhoneDesk\start.bat`.
3. On the PC, open `http://localhost:5182/host.html`.
4. On the phone, open the local address displayed by PhoneDesk and enter the pairing code.
5. Start screen sharing in the PC panel and explicitly enable remote control there.

Keep the PC and phone on the same trusted private network. The pairing/signaling endpoint uses HTTP without TLS; do not use public Wi-Fi, forward port 5182, or expose the app to the Internet.

## Android app

The Android Studio project is in `PhoneDeskAndroid`. Open that folder in Android Studio or build the debug APK with Gradle. A ready-to-install debug APK is included as `PhoneDesk.apk`.

iPhones use the browser and cannot install Android APKs. This prototype shares the PC's main display; it does not provide an extended desktop, USB connection, audio, or Do Not Disturb controls.
