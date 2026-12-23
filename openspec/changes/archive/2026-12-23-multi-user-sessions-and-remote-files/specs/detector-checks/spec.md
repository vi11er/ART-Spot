# Spec Delta

## ADDED Requirements

### Requirement: Remote Browser PCAP Upload
The server SHALL expose `POST /api/pcap/upload?name=<filename>` accepting raw `.pcapng` or `.pcap` bytes (up to 250 MB), parsing them inside the caller's session via the existing PCAP importer, and deleting temporary uploaded files immediately afterward. The WEB UI SHALL automatically use `<input type="file" multiple>` upload when accessed remotely.

#### Scenario: Uploading a capture file from a remote browser
- **WHEN** a remote client uploads a `.pcapng` capture to `POST /api/pcap/upload?name=sample.pcapng`
- **THEN** the server SHALL parse events only into that client's session, return the import summary JSON, and remove the temporary upload folder from `%TEMP%`

### Requirement: Remote Proof Pack ZIP Download
The server SHALL expose `POST /api/checks/lpr/download-proof` and `POST /api/checks/rules/download-proof` returning a valid `application/zip` archive containing the generated proof pack files and cleaning up all temporary files from `%TEMP%` afterward. The WEB UI SHALL trigger a browser download automatically when accessed remotely.

#### Scenario: Downloading LPR and Rule proof packs as ZIP archives
- **WHEN** a remote client requests `POST /api/checks/lpr/download-proof` or `POST /api/checks/rules/download-proof`
- **THEN** the server SHALL respond with HTTP `200`, `Content-Type: application/zip`, `Content-Disposition: attachment`, a valid ZIP containing the proof files, and leave no temporary `ART_Spot_Proof_*` folders behind
