# Bezpośrednie sterowanie RGB / Direct RGB control

## Polski

Wybierz kartę **ASUS TUF Gaming Radeon RX 9070 XT**, a następnie otwórz
**Regulacja → Podświetlenie karty (RGB) → Połącz bezpośrednio z kartą**.
Ustaw kolor stały i jasność, po czym wybierz **Zastosuj RGB**. Przycisk
**Wyłącz podświetlenie** lub jasność 0% ustawia czerń na wszystkich czterech
diodach. Jasność skaluje składowe koloru. Wykrywanie nie zmienia oświetlenia.
Jeśli kontroler pracuje w efekcie sprzętowym, pola koloru zaczynają od bieli.
Na fizycznej karcie ze sterownikiem 32.0.31044.16 potwierdzono odczytem rejestrów
kolor, jasność 50%, wyłączenie i przywrócenie poprzedniego stanu.

Bezpośrednie połączenie korzysta z ADLX w sterowniku AMD. Wymaga wyłącznych
operacji na kontrolerze. Zamknij inne programy RGB przed połączeniem. Jeżeli
OpenRGB działa jako usługa, zatrzymaj ją w systemowym oknie **Usługi**.
Tab i Shift+Tab przechodzą między polami, Ctrl+Enter stosuje kolor, F6
przenosi fokus do stanu, a Esc zamyka okno.

## English

Select the **ASUS TUF Gaming Radeon RX 9070 XT** and open
**Tuning → GPU lighting (RGB) → Connect directly to the GPU**. Choose a
static color and brightness and select **Apply RGB**. **Turn lighting off**
or 0% brightness sets all four LEDs to black. Brightness scales the color
channels. Discovery leaves the lighting as it was. If a hardware effect is
active, the color fields start at white. Register readback on the physical
card with driver 32.0.31044.16 confirmed color, 50% brightness, off and restoration.

Direct control uses ADLX in the AMD driver. Close any other RGB applications
that access the controller first. If OpenRGB runs as a Windows service, stop
it in **Services**. Use Tab and Shift+Tab to move between controls, Ctrl+Enter
to apply the color, F6 to focus status and Esc to close.

## Transport / Komunikacja

The direct option is restricted to PCI device `1002:7550`, subsystem
`1043:0613`. The driver worker checks the PCI identity and the ENE signature
at I²C address `0x67` before selecting any lighting register. It compares all
twelve color bytes and the direct-mode register after writes. If a write
or verification fails, it attempts to restore the previous register values.
RGB settings are separate from ADLX tuning profiles.

- [AMD ADLX I²C API](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/i2c/iadlxi2c/)
- [ENE SMBus protocol](https://github.com/TimP4w/HaloDaemon-plugins/blob/main/ene_smbus/docs/protocol.md)
- [ASUS board profile and ADLX framing](https://github.com/hceve520/signalrgb-asus-tuf-9070XT)
- [OpenRGB connection for other supported boards](RGB.md)
