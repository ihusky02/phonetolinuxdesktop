 # Timeline Changelog / Dziennik Zmian

---

## [2026-12-04] - Bluetooth Call Audio Auto-Routing & Sent SMS Persistence Fix (v1.1.1)

### 🇵🇱 Wersja Polska
- **Automatyczne przekierowanie audio Bluetooth w połączeniach:**
  - Dodano domyślnie włączoną opcję `AutoRouteBluetoothAudio` (z przełącznikiem w Ustawieniach), która automatycznie wywołuje `GET /bluetooth_audio?state=on` przy wybieraniu, odbieraniu i zdarzeniu `call_active` (z ponowieniem dla `MODE_IN_CALL`) oraz `state=off` po zakończeniu rozmowy.
  - Rozszerzono `BluetoothAudioService` o sprawdzanie BlueZ przez D-Bus (`gdbus`) oraz przełączanie profilu `bluez_card.*` na `audio-gateway`.
  - Dodano plug `audio-record` w paczce Snap dla dwukierunkowej komunikacji HFP.
- **Naprawa wyświetlania wysłanych wiadomości SMS:**
  - Dodano bufor oczekujących wysłanych wiadomości (`_pendingOutgoingMessages`) scalany z `/messages`, eliminując znikanie nowo wysłanych SMS podczas cyklicznego pollingu.
  - Naprawiono `PollActiveChatMessagesAsync()`, aby nie czyściło czatu przy pustej odpowiedzi `[]` dla pierwszego wariantu numeru.
  - Po wysłaniu SMS natychmiast aktualizowana jest lista wątków (`RecentConversations`), dodano okresową synchronizację rozmów co ~10 s oraz blokadę zbędnego przeładowania przy odświeżaniu listy.
  - Rozluźniono walidację odpowiedzi HTTP 200 OK w `SmsPlugin`.

### 🇬🇧 English Version
- **Bluetooth Call Audio Auto-Routing:**
  - Added enabled-by-default `AutoRouteBluetoothAudio` setting to automatically activate `GET /bluetooth_audio?state=on` on outgoing, answered, and `call_active` calls and release it on `call_ended`.
  - Added BlueZ D-Bus inspection (`gdbus`) and PipeWire `audio-gateway` profile check in `BluetoothAudioService`.
  - Added `audio-record` plug to the Snap package for two-way HFP voice calls.
- **Sent SMS Visibility Fix:**
  - Added pending outgoing SMS reconciliation so newly sent messages are never cleared by polling before Android Telephony persists them to `content://sms`.
  - Fixed `PollActiveChatMessagesAsync()` not to wipe the chat when the first candidate number format returns `[]`.
  - Updated `SendMessage()` to immediately update/insert the thread in the conversations sidebar, added periodic conversation refresh, and broadened HTTP 200 OK parsing in `SmsPlugin`.

---

## [2026-12-03] - Android 17 / LineageOS 24.0 / Fairphone 5 Compatibility & Snap Packaging (v1.1.0)

### 🇵🇱 Wersja Polska
- **Fairphone 5 i Android 17 (`/pair/` i `/device/info`):**
  - Dodano mapowanie urządzenia Fairphone 5 (`manufacturer="Fairphone"`, `model`/`deviceCode="FP5"`) z dedykowaną grafiką w panelu bocznym.
  - Dodano pełną obsługę `androidVersion="17"` (dowolny string) oraz opcjonalnego pola `batteryLevel: null` i `isCharging`.
- **Strumień SSE (`/sms_stream`):**
  - Jawne kodowanie UTF-8, ignorowanie komentarzy `: ping` i pustych linii, automatyczne wznawianie z backoffem (3–10 s).
  - Aktualizacja istniejącej nakładki połączenia przy kolejnym zdarzeniu `incoming_call` (`Unknown` → nazwa/numer), obsługa `call_active` oraz reset stanu Bluetooth audio po `call_ended`.
  - Dopasowywanie nadawców SMS po numerze i nazwie kontaktu wraz z odświeżaniem wątków i aktywnego czatu.
- **HTTP, błędy i Bluetooth Audio:**
  - Przejście na `GET /call?number=...`, `GET /call?action=answer`, `GET /call?action=end` z pełnym URL-encoding (`+` → `%2B`) oraz obsługą kodów `400/403/500`.
  - Obsługa HTTP `403` dla `/contacts`, HTTP `500` / `success: false` dla `DELETE /delete_conversation` oraz routing audio Bluetooth (`GET /bluetooth_audio?state=on|off`) z obsługą `403/404/500`.
  - Podpowiedź uprawnienia `ACCESS_LOCAL_NETWORK` (Android 17) przy timeoutach sieciowych.
- **WebDAV (port 5001) i UDP 8889:**
  - Preferowanie `<d:displayname>`, dekodowanie `%XX` w `<d:href>`, niekrytyczna obsługa `403 Forbidden` (Scoped Storage) oraz wsparcie metod `MKCOL`, `DELETE`, `HEAD`.
  - Zwracanie `pairingSecret` w odpowiedzi `POST /pair/` oraz zachowanie fallbacku po zapisanym IP + `GET /ping`.
- **Czyszczenie po Fedorze i paczka Snap:**
  - Usunięto pozostałości po RPM/Copr (`phonetolinux.spec`, lokalny `Nuget.config`, `metainfo.xml`, wcommitowane katalogi `out/` i `Library/`).
  - Dodano konfigurację i gotowy pakiet Snap.

### 🇬🇧 English Version
- **Fairphone 5 & Android 17 (`/pair/` & `/device/info`):**
  - Added Fairphone 5 (`FP5`) mapping with dedicated device silhouette, flexible string `androidVersion` (`"17"`), and nullable `batteryLevel`.
- **SSE Stream (`/sms_stream`):**
  - Explicit UTF-8 reading, ignoring `: ping` comment lines, reconnect backoff (3–10s), in-place call overlay updates (`incoming_call`, `call_active`, `call_ended`), and contact/number SMS matching.
- **HTTP, Error Codes & Bluetooth Audio:**
  - Switched `/call` to `GET` with full `Uri.EscapeDataString`, added `403`/`404`/`500` handling across `/contacts`, `/call`, `/delete_conversation`, and `/bluetooth_audio`.
  - Added Android 17 `ACCESS_LOCAL_NETWORK` timeout guidance.
- **WebDAV (port 5001) & UDP 8889:**
  - DisplayName preference, `%XX` href decoding, non-fatal `403` Scoped Storage handling, plus `MKCOL`, `DELETE`, and `HEAD` support.
  - Added `pairingSecret` generation in `POST /pair/` with saved IP + `GET /ping` fallback.
- **Fedora Cleanup & Snap Package:**
  - Removed RPM/Copr leftovers and added Snap packaging.

---

## [2026-10-09] - Multi-Number Contact Dropdown List

### 🇵🇱 Wersja Polska
- **Obsługa wielu numerów telefonów w kontaktach (rozwijalna lista):**
  - Zaktualizowano model `ContactItem` oraz wtyczkę `ContactsPlugin`, aby agregować wszystkie numery telefonów przypisane do pojedynczego kontaktu (grupowanie po nazwie kontaktu i zbieranie unikalnych numerów).
  - Dodano rozwijalną listę (`ComboBox`) w zakładce kontaktów (`MainWindow.axaml`), która pojawia się automatycznie (`HasMultipleNumbers`), gdy do kontaktu jest przypisany więcej niż jeden numer telefonu.
  - Zintegrowano pole wyboru `SelectedPhoneNumber`, dzięki czemu operacje wykonywania połączeń oraz wysyłania wiadomości SMS korzystają z aktualnie wybranego numeru z listy rozwijanej.

### 🇬🇧 English Version
- **Multi-Number Contact Support via Dropdown List:**
  - Updated `ContactItem` model and `ContactsPlugin` to aggregate all phone numbers assigned to a single contact (grouping by contact name and collecting unique numbers).
  - Added a dropdown list (`ComboBox`) in the Contacts tab (`MainWindow.axaml`) that automatically appears (`HasMultipleNumbers`) when a contact has more than one phone number assigned.
  - Integrated `SelectedPhoneNumber`, ensuring that voice calls and SMS message dispatch commands utilize the currently selected number from the dropdown list.

---

## [2026-10-01] - Contact Autocomplete / Filter & Fedora AppStream Metainfo Integration

### 🇵🇱 Wersja Polska
- **Filtrowanie i autouzupełnianie kontaktów z klawiatury:**
  - Wdrożono dynamiczne wyszukiwanie i filtrowanie kontaktów podczas wpisywania liter z klawiatury w zakładce kontaktów (Tab 1).
  - Dodano obsługę zdarzeń `OnTextInput` oraz `OnKeyDown` (w tym cofanie znaku przez `Backspace`) w oknie głównym.
- **Integracja z Centrum Oprogramowania w Fedorze (AppStream Metainfo):**
  - Utworzono plik `io.github.stanislawtlolka.phonetolinuxdesktop.metainfo.xml` zgodny ze standardem freedesktop.
  - Zaktualizowano specyfikację RPM (`phonetolinux.spec`) w celu instalacji pliku metainfo, co pozwala menedżerom oprogramowania (GNOME Software, Discover) na wyświetlanie opisu, zrzutów ekranu oraz historii zmian (changelog).

### 🇬🇧 English Version
- **Contact Search & Keyboard Autocomplete:**
  - Implemented dynamic contact search and filtering while typing on the keyboard in the Contacts tab (Tab 1).
  - Added `OnTextInput` and `OnKeyDown` event handlers (including `Backspace` support) in the main window.
- **Fedora Software Center Integration (AppStream Metainfo):**
  - Created `io.github.stanislawtlolka.phonetolinuxdesktop.metainfo.xml` adhering to freedesktop standards.
  - Updated the RPM spec file (`phonetolinux.spec`) to install the metainfo file, enabling software centers (GNOME Software, Discover) to display rich descriptions, screenshots, and release changelogs.

---

## [2026-09-30] - Real-Time Chat Message Delivery & Auto-Scroll

### 🇵🇱 Wersja Polska
- **Naprawa dostarczania wiadomości w czasie rzeczywistym:**
  - Wdrożono inteligentną normalizację numerów telefonów (`IsSenderActiveChat`) z uwzględnieniem prefiksów (`+48`), spacji oraz myślników w zdarzeniach SSE przychodzących SMS-ów.
  - Dodano asynchroniczne odpytywanie w tle (`PollActiveChatMessagesAsync`) synchronizujące wiadomości aktywnego czatu co 2 sekundy.
- **Automatyczne przewijanie czatu (Auto-Scroll):**
  - Skonfigurowano automatyczne przewijanie `ScrollViewer` do najnowszej wiadomości przy każdej zmianie listy wiadomości.

### 🇬🇧 English Version
- **Real-Time Chat Message Delivery Fix:**
  - Implemented robust phone number normalization (`IsSenderActiveChat`) handling country codes (`+48`), spaces, and dashes for incoming SSE SMS events.
  - Added background chat polling (`PollActiveChatMessagesAsync`) synchronizing active conversation messages every 2 seconds.
- **Automatic Chat Auto-Scroll:**
  - Configured automatic scrolling of the chat `ScrollViewer` to the bottom (latest message) whenever message list updates occur.

---

## [2026-09-28] - Comprehensive Emoji Integration & Twemoji CDN Caching

### 🇵🇱 Wersja Polska
- **Integracja pełnej bazy emoji:**
  - Wdrożono wczytywanie i parsowanie pełnej bazy emoji z pliku `emoji.json` w wtyczce `EmojiPlugin`.
- **Dynamiczne pobieranie i buforowanie Twemoji (CDN):**
  - Dodano automatyczne pobieranie i lokalne buforowanie w `~/.phonetolinux/cache/emojis/` w wysokiej jakości kolorowych grafikach PNG (standard Twemoji 14.0.2) na podstawie kodów Unicode.
  - Zastosowano inteligentny system warstwowy w `MainWindow.axaml` (`Panel` łączący `Image` oraz `TextBlock` jako zapasowy fallback tekstowy), eliminując problem monochromatycznych lub brakujących białych znaków.

### 🇬🇧 English Version
- **Comprehensive Emoji Database Integration:**
  - Implemented loading and parsing of the complete emoji database from `emoji.json` in `EmojiPlugin`.
- **Dynamic Twemoji CDN Caching:**
  - Added automatic downloading and local caching (`~/.phonetolinux/cache/emojis/`) of full-color Twemoji PNG assets based on Unicode code points.
  - Implemented layered rendering in `MainWindow.axaml` combining high-resolution `Image` graphics with a robust `TextBlock` text fallback.

---

## [2026-09-25] - UI & UX Improvements: Chat Conversation Selection & Navigation Rail Vector Icons

### 🇵🇱 Wersja Polska

#### 1. Naprawa podświetlania elementów w liście czatu (Tab 2: Chat)
- **Problem:**
  - W lewym panelu modułu czatu każdy element listy ostatnich rozmów (`RecentConversations`) był opakowany w statyczny kontener `<Border Background="#CC1E1E1E">`.
  - Powodowało to wrażenie, że wszystkie wątki na liście są trwale podświetlone/zaznaczone jednocześnie.
  - Lista korzystała z generycznego `ItemsControl`, który nie zarządzał stanem zaznaczenia elementu i nie synchronizował go z właściwością `SelectedConversation`.
  - Po kliknięciu w element nie dochodziło do uaktualnienia zaznaczenia w ViewModelu, a menu kontekstowe odwoływało się do nieistniejącej bezpośrednio nazwy komendy (`DeleteChatCommand`).
- **Rozwiązanie:**
  - Zastąpiono `ItemsControl` dedykowanym komponentem `ListBox` z dwukierunkowym powiązaniem `SelectedItem="{Binding SelectedConversation}"`.
  - Usunięto sztywne tło `#CC1E1E1E` z elementów, dzięki czemu elementy domyślnie posiadają przezroczyste tło.
  - Zdefiniowano dedykowane pseudoklasy stylów Avalonia UI:
    - `:pointerover` – delikatne, płynne rozjaśnienie tła pod kursorem myszy (`#1AFFFFFF`).
    - `:selected` – czytelne, akcentowe podświetlenie aktywnego wątku (`#253545`).
  - W [`MainViewModel.cs`](file:///home/stanislawtlolka/RiderProjects/phonetolinuxdesktop/ViewModels/MainViewModel.cs):
    - Wdrożono metodę częściową `OnSelectedConversationChanged`, która automatycznie wczytuje historię wiadomości (`LoadMessagesForNumberAsync`) przy zmianie zaznaczenia.
    - Zsynchronizowano właściwość `SelectedConversation` w komendach `SelectConversation` i `SendMessageToContact`.
    - Zabezpieczono zachowywanie aktywnego wątku podczas odświeżania listy (`LoadConversationsAsync`).
    - Dodano alias `DeleteChatCommand => DeleteConversationCommand` dla pełnej kompatybilności powiązań w XAML.

#### 2. Wdrożenie ikon wektorowych w lewym pasku nawigacji
- **Problem:**
  - Przyciski nawigacyjne po lewej stronie od ekranu klawiatury numerycznej (Dialer) oraz pozostałych zakładek wyświetlały zwykłe emoji tekstowe (`📱`, `📇`, `💬`, `⚙️`).
  - Powodowało to niespójność wizualną względem nowoczesnej ikony wektorowej pamięci urządzenia (`Storage / PathIcon`).
- **Rozwiązanie:**
  - W [`Views/MainWindow.axaml`](file:///home/stanislawtlolka/RiderProjects/phonetolinuxdesktop/Views/MainWindow.axaml) zastąpiono elementy `TextBlock` z emoji ostrymi, skalowalnymi ikonami wektorowymi `PathIcon`:
    - **Książka adresowa (Kontakty, Indeks 1):** Karta kontaktowa z popiersiem w kolorze jasnoniebieskim (`#42A5F5`).
    - **Czat (Wiadomości, Indeks 2):** Dymek konwersacji z liniami tekstu w kolorze błękitnym (`#29B6F6`).
    - **Klawiatura numeryczna / Telefon (Dialer, Indeks 0):** Słuchawka telefonu w kolorze zielonym (`#4CAF50`).
    - **Ustawienia (Indeks 3):** Zębatka konfiguracyjna w kolorze neutralnej szarości (`#9CA3AF`) ze wsparciem podświetlenia aktywnej zakładki.

---

### 🇬🇧 English Version

#### 1. Fix Conversation Item Highlight Glitch in Chat List (Tab 2: Chat)
- **Problem:**
  - In the left conversation pane of the Chat module, every item in `RecentConversations` was wrapped inside a static container `<Border Background="#CC1E1E1E">`.
  - In Avalonia's dark theme, this static card background caused every single conversation in the list to appear permanently selected and highlighted at the same time.
  - The conversation list was rendered using a generic `ItemsControl`, which lacks native selection tracking and was not synchronized with `SelectedConversation`.
  - Clicking a conversation item did not assign `SelectedConversation` in the ViewModel, and the context menu delete binding pointed to a mismatched command name.
- **Solution:**
  - Replaced `ItemsControl` with an Avalonia `ListBox` bound to `SelectedItem="{Binding SelectedConversation}"`.
  - Removed the static `#CC1E1E1E` background so unselected items remain transparent.
  - Implemented tailored Avalonia UI style pseudo-classes:
    - `:pointerover` – subtle hover highlight under the cursor (`#1AFFFFFF`).
    - `:selected` – distinct accent highlight for the active thread (`#253545`).
  - In [`MainViewModel.cs`](file:///home/stanislawtlolka/RiderProjects/phonetolinuxdesktop/ViewModels/MainViewModel.cs):
    - Added partial method `OnSelectedConversationChanged` to automatically trigger conversation message loading (`LoadMessagesForNumberAsync`) on selection change.
    - Synchronized `SelectedConversation` across `SelectConversation` and `SendMessageToContact`.
    - Added state preservation to maintain the active conversation selection across background list reloads in `LoadConversationsAsync`.
    - Added the `DeleteChatCommand => DeleteConversationCommand` alias for robust XAML binding compatibility.

#### 2. Modern Vector Path Icons in Left Navigation Rail
- **Problem:**
  - The navigation rail situated immediately to the left of the numeric keypad dialer and other tabs relied on raw text emojis (`📱`, `📇`, `💬`, `⚙️`).
  - This looked inconsistent alongside the modern vector `PathIcon` used for the Storage tab.
- **Solution:**
  - In [`Views/MainWindow.axaml`](file:///home/stanislawtlolka/RiderProjects/phonetolinuxdesktop/Views/MainWindow.axaml), replaced all emoji `TextBlock`s with crisp, scalable vector `PathIcon` elements:
    - **Address Book (Contacts, Index 1):** Contact badge/card icon in bright blue (`#42A5F5`).
    - **Chat (Messages, Index 2):** Speech bubble conversation icon in light blue (`#29B6F6`).
    - **Numeric Dialer / Phone (Dialer, Index 0):** Phone handset icon in material green (`#4CAF50`).
    - **Settings (Index 3):** Settings gear icon in neutral gray (`#9CA3AF`) with full active-tab highlight support.
