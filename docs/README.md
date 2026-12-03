<img width="1920" height="1080" alt="PhoneToLinux Desktop Screenshot" src="https://github.com/user-attachments/assets/ab01e90e-5e46-417d-888f-8b2ef8cad087" />

# PhoneToLinux Desktop

A modern desktop application built with Avalonia UI and .NET 10 for integrating Android smartphones (including Android 17 / LineageOS 24.0 and Fairphone 5) directly into the Linux desktop environment.

---

## 🇬🇧 English Documentation

### What Works
- **Fairphone 5 & Android 17 Support**: Dedicated Fairphone 5 (`FP5`) recognition with custom device graphic, Android 17 (`API 37`) support, battery/charging telemetry, and `ACCESS_LOCAL_NETWORK` diagnostics.
- **Voice Calls & Bluetooth Audio**: Place, answer, and end phone calls with real-time SSE state synchronization (`incoming_call`, `call_active`, `call_ended`) and Bluetooth HFP / LE Audio routing.
- **SMS Integration**: Send and receive SMS messages with real-time UTF-8 SSE synchronization.
- **Contact Search & Multi-Number Support**: Dynamic keyboard autocomplete, search filtering, and dropdown selector for contacts with multiple phone numbers.
- **IP Auto-Detection**: Signed UDP discovery (port `8889`), saved IP + `/ping` fallback, and local subnet scanning (`DeviceIpResolver`).
- **Remote File Browser (WebDAV)**: Browse, download, upload, create folders (`MKCOL`), delete items (`DELETE`), and inspect metadata (`HEAD`) over WebDAV (port `5001`).
- **Native Notifications**: Linux desktop notifications via `notify-send`.
- **Security & Privacy**: AES-256 encrypted session storage, HMAC-SHA256 discovery, and patched D-Bus protocols.

### Installation (Snap)

```bash
sudo snap install --dangerous ./phonetolinuxdesktop_1.1.0_amd64.snap
phonetolinuxdesktop
```

---

## 🇵🇱 Polska Dokumentacja

### Co działa
- **Obsługa Fairphone 5 i Android 17**: Rozpoznawanie Fairphone 5 (`FP5`) z dedykowaną grafiką, wsparcie Androida 17 (`LineageOS 24.0`), status baterii oraz komunikaty diagnostyczne dla uprawnienia sieci lokalnej.
- **Połączenia głosowe i audio Bluetooth**: Wykonywanie, odbieranie i kończenie połączeń z synchronizacją SSE (`incoming_call`, `call_active`, `call_ended`) i przełącznikiem audio Bluetooth (HFP / LE Audio).
- **Wiadomości SMS**: Wysyłanie i odbieranie SMS z synchronizacją wątków w czasie rzeczywistym przez UTF-8 SSE.
- **Kontakty z wieloma numerami**: Dynamiczne wyszukiwanie z klawiatury i lista rozwijana numerów.
- **Automatyczne wykrywanie IP**: Podpisane odkrywanie UDP (port `8889`), fallback po zapisanym IP + `/ping` oraz skanowanie podsieci.
- **Eksplorator plików (WebDAV)**: Przeglądanie, pobieranie, wysyłanie, tworzenie katalogów (`MKCOL`), usuwanie (`DELETE`) oraz metadane (`HEAD`) na porcie `5001`.
- **Powiadomienia natywne**: Powiadomienia systemowe (`notify-send`).
- **Bezpieczeństwo**: Szyfrowanie sesji kluczem AES-256 oraz aktualne pakiety D-Bus.

### Instalacja (Snap)

```bash
sudo snap install --dangerous ./phonetolinuxdesktop_1.1.0_amd64.snap
phonetolinuxdesktop
```
