# AMD drivers and GPU support

## English

**Driver Only is the recommended AMD installation type for Radeoner.** Download
the correct package for your GPU and Windows version. In the AMD installer,
open **Additional Options** and choose **Driver Only**. The installer can still
be called AMD Software: Adrenalin Edition. Driver Only installs the display
driver without the Adrenalin control panel. If you keep the panel, use one
application for tuning and turn off automatic profiles or tuning in the other.
[AMD installer guide](https://www.amd.com/en/resources/support-articles/faqs/RSX2-INSTALL.html)

For a normal update, leave **Factory Reset** off. For a clean reinstall or
troubleshooting, consider Factory Reset if the installer offers it. AMD says it
removes previous AMD Software packages, temporarily pauses Windows Update,
restarts the PC and removes the ability to roll back to the previous driver.
Laptop and prebuilt PC owners should also check the manufacturer's driver and
release notes. [AMD Auto-Detect and installation options](https://www.amd.com/en/resources/support-articles/faqs/gpu-131.html)

| Layer | Role |
| --- | --- |
| Windows display device and Driver Store | Windows selects the applicable signed package using hardware IDs, INF matching and driver rank. |
| AMD display driver | Provides the actual Windows graphics support and publishes the installed driver version. |
| ADLX, `amdadlx64.dll` | Radeoner loads it from System32 in a helper process and queries each GPU for monitoring and tuning. |
| Legacy ADL, `atiadlxx.dll` | A separate AMD interface with different Overdrive generations. Its presence alone does not confirm features on a GPU. |
| Adrenalin control panel | Optional UI in AMD's Default/Minimal install types. |
| OpenRGB | Separate lighting backend with its own device support and SDK connection. |

The local read-only inventory found a signed Radeon 880M display driver
32.0.32015.12012, ADLX 1.5.0.124 and ADL 7.26.20.1616. This describes the
tested machine and driver. On other cards, the driver, board firmware and cooling
controller determine what Radeoner can show. Current ADLX controls include clocks,
voltage or offsets, percentage power limit, and supported fan settings. Some
older ADLX cards already expose adjustable GPU and VRAM performance states.
If ADLX initialization fails, Windows inventory can still list AMD adapters and
their installed driver versions.

**Update through Radeoner.** Select a GPU and choose **Check for AMD driver
updates** in Settings or the tray menu. If the driver is current, choose **OK**.
If an update is available, choose **Download**, then **Install** in the same
window. The download action accepts the AMD license linked there. Use
**Change AMD product page** if the automatic product lookup cannot identify
the card. Enter the English AMD driver page for that product. AMD can list
several Windows driver versions in one release. Radeoner uses Windows SetupAPI
to identify the compatible display INF and compares its version with the
installed one.

The download shows a percentage when AMD supplies the package size.
The progress bar indicates ongoing work during package verification and
installation. F6 focuses the current status for screen readers. Use **Cancel**
or Escape to stop downloading or preparing the package and return to the
update offer.

**Offline or first installation.** Copy the full AMD driver EXE to the target
computer or a USB drive. In **Settings → AMD driver update**, choose **Open
AMD package from file** and then **Install** after verification. Radeoner can
identify the PCI display adapter before Windows has installed the AMD driver,
including when Windows uses Microsoft Basic Display Adapter. Windows must be
able to verify the AMD signature with local trust data. Radeoner extracts the
display files and installs the compatible signed INF. It offers to disable
recognized optional AMD background components after a successful installation.

Windows requests administrator privileges when starting Radeoner. At download
time Radeoner verifies the AMD signature and prepares the display driver.
At installation it checks the device and installed version again, then asks
Windows to install using its normal driver ranking.
It extracts the display directory from the signed AMD executable as an
archive. AMD Setup, chipset, NPU and separate audio installers are outside
this workflow. Windows may install the display driver's runtime components
declared in the INF. Radeoner uses its protected DriverDownloads folder under
Program Files, clears the downloaded and extracted files and reports
whether Windows needs a restart. On laptops and handhelds, check the PC
manufacturer’s driver guidance.
[AMD package and release notes](https://www.amd.com/en/resources/support-articles/release-notes/RN-RAD-WIN-26-11-2.html) ·
[Microsoft display driver installation API](https://learn.microsoft.com/en-us/windows/win32/api/newdev/nf-newdev-updatedriverforplugandplaydevicesw) ·
[Microsoft driver package selection](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/overview-of-the-driver-selection-process)

**Older cards and more controls.** AMD documents reduced ADLX functionality on
some legacy drivers and a separate initialization path that does not cover all
devices. On cards outside ADLX, evaluate a read-only ADL fallback first by
querying `ADL2_Overdrive_Caps` per adapter and supporting only verified
Overdrive generations. A real legacy card and its last supported driver are
needed to confirm sensor units, valid ranges and safe readback. ADLX also
documents preset tuning and a percentage-based TDC limit. AMD calls for
application validation of TDC, so both are candidates for testing on hardware.
[ADLX compatibility](https://gpuopen.com/manuals/adlx/programming-with-adlx/adlx-programming-guide/specifications/compatibility/) ·
[ADL Overdrive capabilities](https://gpuopen-librariesandsdks.github.io/adl/group__OVERDRIVE5API.html) ·
[ADLX GPU tuning interfaces](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/gpu-tuning/) ·
[AMD TDC validation note](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/gpu-tuning/iadlxmanualpowertuning/settdclimit/)

## Polski

**Do Radeonera zalecamy instalację Driver Only.** Pobierz paczkę właściwą
dla karty i wersji Windows, a w instalatorze AMD wybierz **Opcje dodatkowe →
Driver Only (Tylko sterownik)**. Paczka może mieć nazwę Adrenalin Edition.
W tym trybie AMD instaluje sterownik grafiki bez panelu Adrenalin. Jeśli
zostawiasz panel, strojenie wykonuj w jednym programie. W drugim wyłącz
automatyczne profile lub strojenie.
[Instrukcja instalatora AMD](https://www.amd.com/en/resources/support-articles/faqs/RSX2-INSTALL.html)

Przy zwykłej aktualizacji zostaw **Factory Reset** wyłączony. To opcja przy
czystej reinstalacji lub rozwiązywaniu problemów. Usuwa poprzednie paczki AMD,
tymczasowo wstrzymuje Windows Update, uruchamia komputer ponownie i wyłącza
możliwość powrotu do poprzedniej wersji sterownika. W laptopach i gotowych
komputerach sprawdź też pakiet i zalecenia producenta.
[AMD Auto-Detect i opcje instalacji](https://www.amd.com/en/resources/support-articles/faqs/gpu-131.html)

Windows dopasowuje podpisany pakiet sterownika do identyfikatorów sprzętu i
plików INF. Radeoner korzysta z ADLX z System32 we własnym procesie pomocniczym.
Starsze ADL jest osobnym API z kilkoma generacjami Overdrive. OpenRGB to osobna
warstwa podświetlenia. Lokalny odczyt wykazał podpisany sterownik Radeon 880M
32.0.32015.12012, ADLX 1.5.0.124 i ADL 7.26.20.1616.

**Aktualizacja z Radeonera.** Wybierz kartę i kliknij **Sprawdź aktualizację
sterownika AMD** w Ustawieniach lub w menu ikony programu w zasobniku.
Jeśli sterownik jest aktualny, wybierz **OK**. Jeśli jest aktualizacja,
wybierz **Pobierz**, a potem **Zainstaluj** w tym samym oknie. Przycisk
Pobierz akceptuje warunki licencji AMD dostępne w tym oknie. Jeśli Radeoner
nie rozpozna produktu automatycznie, użyj **Zmień stronę produktu AMD**
i wklej adres angielskiej strony sterowników tej karty. Windows dopasowuje
INF grafiki do wybranej karty, a Radeoner porównuje jego wersję z zainstalowaną.

Podczas pobierania widać procent, jeśli AMD podaje rozmiar pakietu. Pasek
sygnalizuje też trwające sprawdzanie pakietu i instalację. F6 przenosi fokus
do bieżącego stanu. **Anuluj** lub Escape przerywa pobieranie albo
przygotowanie pakietu i wraca do oferty aktualizacji.

**Instalacja offline lub po formacie.** Zapisz pełny pakiet EXE ze strony AMD
na tym komputerze albo na pendrivie. W **Ustawienia → Aktualizacja sterownika
AMD** wybierz **Otwórz pakiet AMD z pliku**, a po sprawdzeniu **Zainstaluj**.
Radeoner rozpoznaje kartę PCI także przed instalacją sterownika AMD, w tym
gdy Windows używa podstawowej karty graficznej Microsoft. Windows weryfikuje
podpis AMD na podstawie lokalnych danych zaufania. Radeoner rozpakowuje
pliki grafiki i instaluje pasujący, podpisany INF. Po udanej instalacji
pyta o wyłączenie rozpoznanych dodatkowych składników AMD działających w tle.

Windows prosi o uprawnienia administratora podczas uruchamiania Radeonera.
Przy pobieraniu Radeoner sprawdza podpis AMD i przygotowuje sterownik. Przy
instalacji ponownie sprawdza kartę i zainstalowaną wersję, po czym zleca Windows
aktualizację według systemowej kolejności preferencji. Program używa folderu
sterownika grafiki wyjętego z podpisanego
archiwum AMD. Podczas instalacji Windows może użyć wymaganych komponentów
grafiki zgłoszonych przez INF. Radeoner pobiera do własnego chronionego folderu
DriverDownloads pod Program Files, sprząta pobrane i rozpakowane pliki i informuje,
czy trzeba ponownie uruchomić komputer. Dla laptopa i konsoli przenośnej
sprawdź też zalecenia producenta urządzenia.
[Sterowniki AMD](https://www.amd.com/en/support/download/drivers.html) ·
[Systemowe API instalacji sterownika](https://learn.microsoft.com/en-us/windows/win32/api/newdev/nf-newdev-updatedriverforplugandplaydevicesw) ·
[Jak Windows wybiera pakiet](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/overview-of-the-driver-selection-process)

**Starsze karty i nowe ustawienia.** Dla starszych kart z ADLX Radeoner już
obsługuje stany wydajności GPU i VRAM, jeśli sterownik je udostępnia. Gdy ADLX
nie startuje, odczyt Windows identyfikuje kartę i wersję sterownika. Kolejnym
etapem może być odczyt czujników przez ADL. Weryfikacja obejmie wersję Overdrive,
jednostki i zakresy na fizycznej karcie z jej ostatnim zgodnym sterownikiem.
Układy z nowszym ADLX mogą udostępniać dodatkowe tryby strojenia i limit prądu
TDC w procentach. AMD zaleca zweryfikować działanie TDC w aplikacji na sprzęcie.
[Zgodność ADLX](https://gpuopen.com/manuals/adlx/programming-with-adlx/adlx-programming-guide/specifications/compatibility/) ·
[Starsze API Overdrive](https://gpuopen-librariesandsdks.github.io/adl/group__OVERDRIVE5API.html) ·
[Limit TDC](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/gpu-tuning/iadlxmanualpowertuning/settdclimit/)
