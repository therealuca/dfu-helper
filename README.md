# DFU Guide 2.4 for Windows

Run **DFU Guide 2.4.exe** on Windows 10 or 11. Connect one iPhone, iPad, or iPod touch using a USB data cable. When Apple Mobile Device Service reports a supported hardware identifier, the guide selects the corresponding sequence while idle. If the model is unavailable, unlock the device and check that it appears in Apple Devices or iTunes. You can also select its family and model group yourself.

- **Start guide** requests Recovery Mode for one connected mobile device that matches the guide. When Windows confirms the switch, the app plays a ping if Sound cues are enabled and waits for you to select **Start DFU countdown**. If the device was already in Recovery Mode, **Start guide** goes straight to the countdown. If recovery cannot be confirmed, retry or use the manual guide.
- On newer iPhones and iPads, press **Space** when the screen goes black, at the moment you add the second button. The final mobile step waits up to ten seconds for Windows to detect DFU. Release the remaining button when DFU is detected or the timer reaches zero.
- **Auto-select model** lets you control whether the guide changes selection when a supported device is detected. During a countdown, the app keeps your selected sequence.
- **Exit mode** requests a normal reboot over USB when Windows exposes a single supported mobile device in Recovery Mode. For DFU, Mac, multiple recovery devices, or an unavailable USB restart, the app shows the force-restart steps for the selected model.
- **Esc** resets the guide. Use **Sound cues** to toggle Windows sounds.
- Windows reports DFU and Recovery Mode over USB. Connect only the device you want to guide so the reported mode is easy to identify. Exact model identification uses the installed Apple Mobile Device Service over loopback and reads the ProductType hardware identifier in normal operation.
- For a Mac, the Windows app serves as a timer. Connect the affected Mac to another Mac running macOS 14 or later and confirm DFU in Finder on that Mac. Use the DFU port link in the app to find the right port.
- Entering DFU mode is separate from restoring firmware. If you choose Restore in Apple's software, it can erase the device.

## Build

Unzip the source, then run `Build.ps1` in PowerShell. It uses the .NET Framework compiler included with Windows 10 and 11 and places the executable alongside the script by default.

## References

- [iFixit DFU button sequences](https://www.ifixit.com/News/41428/everything-you-need-to-know-about-dfu-mode-for-ios-devices)
- [Apple’s Windows USB connection guide](https://support.apple.com/en-ie/108643)
- [Apple’s iPad button positions](https://support.apple.com/en-us/102642)
- [Apple’s Mac firmware and DFU guide](https://support.apple.com/en-us/108900)
- [Apple’s Mac DFU port guide](https://support.apple.com/en-us/120694)
- [libirecovery USB identifiers](https://github.com/libimobiledevice/libirecovery/blob/master/include/libirecovery.h)
- [libusbmuxd protocol reference](https://github.com/libimobiledevice/libusbmuxd/blob/master/src/libusbmuxd.c)

- [libimobiledevice Recovery Mode request](https://github.com/libimobiledevice/libimobiledevice/blob/master/src/lockdown.c)
- [Apple mobile force-restart instructions](https://support.apple.com/en-us/108969)
- [libirecovery normal boot sequence](https://github.com/libimobiledevice/libirecovery/blob/master/tools/irecovery.c#L714-L735)

