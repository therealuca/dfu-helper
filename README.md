# DFU Helper

DFU Helper is a portable Windows app that guides you into Apple’s Device Firmware Update (DFU) mode. It shows the button sequence for your model, counts down each hold, and reports when Windows detects Recovery Mode or DFU.

## Download

Download it from the releases tab (yep that easy).

## Quick start

1. Connect your iPhone, iPad, or iPod touch with a USB data cable. Unlock it and tap **Trust** if prompted.
2. Confirm the detected model or select it manually.
3. Click **Start guide**. If the app puts your device into Recovery Mode, it waits for you to click **Start DFU countdown**.
4. Follow the button prompts. The final step gives Windows up to 10 seconds to detect DFU and stops early when DFU is detected.

## Exit Recovery Mode or DFU

Click **Exit mode** beside **Reset**. The app can request a USB reboot from Recovery Mode for a supported device. For DFU, or when a USB reboot is unavailable, it shows the force-restart steps for your selected model.

## Requirements

- Windows 10 or 11
- Apple Devices or iTunes for automatic model detection and entry into Recovery Mode
- For Mac DFU, a second Mac running macOS 14 or later to confirm DFU in Finder

## License

See [LICENSE](LICENSE).
