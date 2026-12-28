# SnapCam Architecture

## Status

Planned architecture for the first public release. This document describes the intended design, not a shipped product.

## Product boundary

SnapCam turns an Android phone camera into an OS-level virtual webcam on Windows for ordinary calls, streaming, and recording. It is not a KYC/liveness bypass tool. Strict identity services may detect or reject virtual cameras.

## MVP scope

The first release is deliberately narrow:

- Wi-Fi/LAN transport only
- QR pairing with an ephemeral session token
- 720p30 video
- Android sender app
- Windows receiver with live preview
- Windows virtual camera selectable by compatible applications
- Clean install/uninstall
- Public GitHub Release with APK, Windows installer, and SHA-256 hashes

USB/ADB, internet/WebRTC, microphone passthrough, advanced camera controls, and paid features are later phases.

## Planned components

```text
snapcam/
├── android-app/        # Kotlin Android sender
├── windows-app/        # Windows receiver, pairing, preview, settings
├── windows-vcam/       # Windows virtual-camera driver/DLL
├── signaling-worker/   # Future internet signaling service
└── docs/
```

### Android sender

Planned responsibilities:

- Camera capture and preview
- QR scanning and session authentication
- Video encoding and LAN streaming
- Foreground service while streaming
- Camera switching and basic stream state
- Clear permission and connection errors

### Windows receiver

Planned responsibilities:

- QR generation and session management
- LAN listener and sender authentication
- Video decode and live preview
- Frame conversion for the virtual camera
- Driver/install status and understandable error messages
- System tray and settings after the core path is stable

### Windows virtual camera

Planned responsibilities:

- Register as a selectable Windows camera
- Consume frames produced by the receiver
- Provide a safe placeholder frame when no phone is connected
- Handle consumer start/stop without freezing the receiver
- Clean registration and unregistration during install/uninstall

The exact Windows camera technology must be validated with real target applications before locking the implementation. DirectShow compatibility and modern Media Foundation behavior both need testing.

### Signaling worker

Not required for the Wi-Fi MVP. It is reserved for a later internet/WebRTC phase, where signaling, abuse limits, TURN cost, and privacy rules must be designed before launch.

## Data flow (MVP)

```text
Android camera
  → encode
  → authenticated Wi-Fi/LAN stream
  → Windows receiver decode/preview
  → frame conversion / shared frame path
  → Windows virtual camera
  → call, streaming, or recording application
```

## Security and privacy requirements

- Pairing tokens must be ephemeral and single-session.
- The receiver must not accept an unauthenticated sender on the LAN.
- Video/control encryption on the local network must be explicitly designed and tested.
- No video should be uploaded to a server in the Wi-Fi MVP.
- Logs must not contain tokens, private network details beyond what is needed for local debugging, or user video.
- Signing keys, passwords, and secrets never enter the repository or shared Drive handoff.

## Build and release plan

GitHub Actions is the release build path:

1. Android job on Ubuntu builds the APK/AAB.
2. Windows job on `windows-latest` builds the receiver, virtual-camera component, and installer.
3. Automated checks run where possible.
4. Real-device testing is completed on Hamid's Android phone and Windows machine.
5. GitHub Releases publishes the APK, installer/portable package, release notes, and SHA-256 hashes.

A Linux-only build is not sufficient proof for Windows registration, camera selection, firewall behavior, or application compatibility.

## Acceptance checks for MVP

- Phone and PC pair by QR on the same Wi-Fi network.
- Preview is stable at 720p30 for an extended session.
- SnapCam can be selected in the agreed target Windows applications.
- Disconnect/reconnect behavior is understandable and does not freeze the receiver.
- Placeholder behavior is safe when the phone disconnects.
- Install and uninstall leave no broken camera registration.
- Release artifacts match their published SHA-256 hashes.
