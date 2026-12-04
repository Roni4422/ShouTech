# StDevId — device identity agent

StDevId is a small Windows user-session helper. It reuses the ERP installation identity and component-hash format; it is not a second license engine.

## Behavior

- --install --home <ERP-folder> registers a per-user Windows logon task; it does not require administrator elevation. --uninstall removes it.
- --watch runs quietly in the user's session, checks network availability every 30 seconds, and contacts the vendor server when first online, after a network reconnection, or when the server-directed check interval is due. The server may set a 5-minute to 24-hour interval; failures use exponential retry. If the server URL is not configured yet, the watcher stays alive but sends nothing, so later configuration takes effect without reinstalling.
- --once performs one check immediately. --self-test tests cryptographic primitives without contacting a server.
- It reads Licensing.Activation.ActivationServer and OnlineServices.DeviceCheckInEndpoint from cfg/appset.json. The endpoint defaults to /devices/checkin; HTTPS is mandatory except loopback development endpoints.
- It shares %LOCALAPPDATA%\ShouTech\ERP\Settings\device.id and installation-key.dat with the ERP. The installation RSA private key is protected with Windows DPAPI CurrentUser, so the scheduled task must run as the same Windows user as the ERP.
- It reads the system physical-disk serial (falling back to the system-volume serial when unavailable), motherboard/BIOS identifiers, MachineGuid, and an active NIC. It sends only the persistent installation ID, app/OS version, the public installation key and its fingerprint, and component hashes. Raw disk, board, BIOS, MAC, Windows user, company, customer, and employee values are not sent by this agent.
- Requests are signed with the installation RSA-PSS key and carry timestamp + nonce + body hash. The response must be signed by the vendor release key, target the same device, carry a strictly increasing sequence, and provide a bounded next-check interval. Invalid or replayed responses are rejected.
- State and the last signed acknowledgement are stored under Settings. Logs contain no hardware hashes or serials and rotate at 1 MiB.

## Server contract — required before production activation

POST /devices/checkin accepts JSON with schemaVersion, deviceId, appVersion, osVersion, fingerprint (component SHA-256 hashes), fingerprintQuality, substantiveCount, installationPublicKey, installationPublicKeyFingerprint, and sentAtUtc.

Headers: X-ShouTech-DeviceId, X-ShouTech-Timestamp, X-ShouTech-Nonce, X-ShouTech-Signature. The server verifies the signature over the exact request body using this canonical UTF-8 message:

    POST
    /devices/checkin
    <lowercase SHA-256 of exact body bytes>
    <unix timestamp>
    <nonce>

The server must enforce timestamp skew, nonce uniqueness, per-device rate limits, public-key continuity/rotation rules, and explicit enrollment/approval. A newly seen key must not automatically gain a license; it stays pending until associated with a valid license by the activation workflow or vendor operator.

A successful response is a vendor-key RSA-PSS signed envelope. Its payload contains deviceId, strictly increasing sequence, status, nextCheckSeconds, and issuedAtUtc. The signature is RSA-PSS-SHA256 over the exact UTF-8 payload string.

The agent does not grant modules or change ERP entitlement state. The local signed-license evaluator remains authoritative offline; the existing signed-verdict path remains the only path that can apply a server enforcement verdict. Online-only licenses need a separately defined signed lease and grace policy in the entitlement engine.

## Release gate

The repository currently has no production /devices/checkin server endpoint. The client and wire contract can be built and tested locally, but the agent must remain disabled in customer packages until the server endpoint, enrollment/approval workflow, audit retention, privacy notice/EULA, and key-rotation procedure are deployed and verified. A network failure never invalidates a dongle or offline-file license.
