# Optional TrueNAS checksum service

Use this when reading files back over SMB slows down imports. The camera still sends every source file to Windows. The service reads saved files on the NAS and returns SHA-256, byte count and modification time. Windows compares those results with the import. This does not create an independent backup.

## 1. Prepare the service

Use a private LAN address on a Docker host such as TrueNAS SCALE. Do not forward the service port to the internet. Mount only the media folders you want checked. The service account must be able to read those folders. Do not change existing media permissions to make the container run.

In a dedicated private configuration directory outside your SMB shares, place [server.py](server.py). Run the following on the server in that directory, substituting its LAN address. Use a trusted terminal. The last two commands display the certificate fingerprint and a secret to transfer to Windows once.

```sh
umask 077
openssl req -x509 -newkey rsa:3072 -nodes -days 825 -subj '/CN=camera-checksum' \
  -addext 'subjectAltName=IP:192.0.2.10' -keyout server.key -out server.crt
token=$(openssl rand -hex 32)
printf '%s' "$token" | sha256sum | cut -d' ' -f1 > token.sha256
openssl x509 -in server.crt -noout -fingerprint -sha256
printf '%s\n' "$token"
unset token
```

Allow the chosen container UID to read the private directory and its files. Protect the private key and never commit configuration secrets. On TrueNAS, create a custom YAML app using the example below. Replace the address, UID, GID and host paths. Each path below `/media` must match its relative path under the Windows share root, including case. Add individual review folders if desired.

```yaml
services:
  verifier:
    image: python:3.13-slim-bookworm
    command: ["python", "-I", "-B", "/config/server.py"]
    user: "1000:1000"
    read_only: true
    cap_drop: [ALL]
    security_opt: ["no-new-privileges:true"]
    restart: unless-stopped
    ports: ["192.0.2.10:18763:8443"]
    volumes:
      - /mnt/pool/private/verifier:/config:ro
      - /mnt/pool/photos/JPEG:/media/JPEG:ro
      - /mnt/pool/photos/RAW:/media/RAW:ro
      - /mnt/pool/photos/VIDEO:/media/VIDEO:ro
```

## 2. Connect Windows

Run the following in PowerShell as the Windows user who runs the importer. Replace the first two values with the matching UNC root and service URL. Paste only the SHA-256 fingerprint bytes, with or without colons. The token is encrypted for your Windows account using DPAPI.

```powershell
$root = '\\NAS\Photos'
$url = 'https://192.0.2.10:18763/v1/sha256'
$pin = Read-Host 'Certificate SHA-256 fingerprint'
$secret = Read-Host 'Service token' -AsSecureString
$dir = Join-Path $env:LOCALAPPDATA XT6Import
New-Item -ItemType Directory -Force -Path $dir | Out-Null
ConvertFrom-SecureString $secret | Set-Content "$dir\nas-token.dpapi" -Encoding ASCII
@($root,$url,$pin) | Set-Content "$dir\nas.txt" -Encoding UTF8
```

The mapping applies to files under that UNC root across profiles. Other destinations use Windows. To disable the service for new imports, rename `nas.txt` to `nas.disabled`. Update the pinned fingerprint whenever replacing the server certificate. Rotate the token if exposed.

## 3. Test without a camera

After a successful import with every destination under the mapped root, run `.\CheckNas.exe` in the build or install directory. It checks every unique destination against the last reconciliation report, with no SMB content fallback. It never imports, deletes or formats anything.

During ordinary imports, a connection, authentication or service failure switches remaining checks to Windows for that import. If a returned checksum or metadata disagrees, keep both cards intact and investigate the destination. Check the exact UNC mapping, filename case, file times, certificate and token. Never use a different copy or snapshot of the share as the verification target.
