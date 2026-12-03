<img width="1920" height="1080" alt="PhoneToLinux Desktop Screenshot" src="https://github.com/user-attachments/assets/ab01e90e-5e46-417d-888f-8b2ef8cad087" />

# PhoneToLinux Desktop

A modern desktop application built with Avalonia UI and .NET 10 for integrating Android smartphones (including Android 17 / LineageOS 24.0 and Fairphone 5) directly into the Linux desktop environment.

---

## 🇬🇧 English Documentation

### What Works
- **Fairphone 5 & Android 17 Support**: Dedicated Fairphone 5 (`FP5`) recognition with custom device graphic, full support for Android 17 (`API 37`), battery/charging status reporting, and `ACCESS_LOCAL_NETWORK` diagnostics.
- **Voice Calls & Bluetooth Audio**: Place, answer, and end calls directly from Linux with live state transitions (`incoming_call` → `call_active` → `call_ended`) and Bluetooth HFP / LE Audio routing (`GET /bluetooth_audio`).
- **SMS Integration**: Send and receive SMS messages with real-time UTF-8 SSE synchronization (`: ping` keepalive handling, automatic reconnect backoff, contact-name & phone-number matching).
- **IP Auto-Detection & Pairing**: Automatic IP resolution via signed UDP discovery (port `8889`), saved IP + `/ping` fallback, and local subnet scanning.
- **Remote File Browser (WebDAV)**: Browse, download, upload, create folders (`MKCOL`), delete items (`DELETE`), and inspect metadata (`HEAD`) over WebDAV (port `5001`) with Android Scoped Storage `403` handling.
- **Native Notifications**: Linux desktop notifications via `notify-send`.
- **Security & Privacy**: AES-256 encrypted session storage, HMAC-SHA256 authenticated discovery, and patched D-Bus protocols.

### Installation (Snap)

Install the prebuilt `.snap` package:

```bash
sudo snap install --dangerous ./phonetolinuxdesktop_1.1.0_amd64.snap
```

Run the application:

```bash
phonetolinuxdesktop
```

### Required Local Firewall Ports
Make sure your Linux firewall allows local network traffic on:
- **TCP 5000** — Pairing listener (`/pair/`) and Android HTTP/SSE API (`/sms_stream`, `/call`, `/send_sms`, `/contacts`, `/device/info`, `/bluetooth_audio`)
- **TCP 5001** — Phone WebDAV storage server
- **UDP 8889** — Signed local network device auto-discovery

---

## 🇵🇱 Polska Dokumentacja

### Co działa
- **Obsługa Fairphone 5 i Android 17**: Dedykowane rozpoznawanie urządzenia Fairphone 5 (`FP5`) wraz z grafiką urządzenia, pełna zgodność z Androidem 17 (`LineageOS 24.0`), wyświetlanie poziomu baterii i ładowania oraz diagnostyka uprawnienia sieci lokalnej (`ACCESS_LOCAL_NETWORK`).
- **Połączenia głosowe i audio Bluetooth**: Wykonywanie, odbieranie i kończenie połączeń z płynnymi przejściami stanów (`incoming_call` → `call_active` → `call_ended`) oraz przekierowaniem dźwięku przez Bluetooth (HFP / LE Audio).
- **Wiadomości SMS**: Wysyłanie i odbieranie SMS z pełną synchronizacją wątków w czasie rzeczywistym przez UTF-8 SSE (ignorowanie komentarzy `: ping`, automatyczne wznawianie z backoffem, dopasowywanie po numerze i nazwie kontaktu).
- **Automatyczne wykrywanie IP i parowanie**: Wykrywanie przez podpisany UDP broadcast (port `8889`) z fallbackiem po zapisanym IP + `/ping` oraz skanowaniem podsieci.
- **Eksplorator plików (WebDAV)**: Przeglądanie, pobieranie, wysyłanie, tworzenie katalogów (`MKCOL`), usuwanie (`DELETE`) oraz odczyt metadanych (`HEAD`) na porcie `5001` z obsługą ograniczeń Android Scoped Storage (`403 Forbidden`).
- **Powiadomienia natywne**: Powiadomienia systemowe Linux (`notify-send`).
- **Bezpieczeństwo**: Szyfrowanie sesji AES-256, podpisywanie HMAC-SHA256 oraz aktualne pakiety D-Bus.

### Instalacja (Snap)

Zainstaluj gotową paczkę `.snap`:

```bash
sudo snap install --dangerous ./phonetolinuxdesktop_1.1.0_amd64.snap
```

Uruchom aplikację:

```bash
phonetolinuxdesktop
```

### Wymagane porty zapory sieciowej
Upewnij się, że zapora sieciowa w systemie Linux przepuszcza ruch w sieci lokalnej dla portów:
- **TCP 5000** — Serwer parowania (`/pair/`) oraz komunikacja HTTP/SSE z telefonem
- **TCP 5001** — Serwer plików WebDAV na telefonie
- **UDP 8889** — Automatyczne wykrywanie telefonu w sieci lokalnej
