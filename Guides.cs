using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DfuGuide
{
    internal sealed class Step
    {
        internal readonly string Title, Detail, Action, Timing;
        internal readonly int Seconds;
        internal readonly bool WaitForDfu;

        internal Step(string title, string detail, string action, string timing, int seconds = 0, bool waitForDfu = false)
        {
            Title = title;
            Detail = detail;
            Action = action;
            Timing = timing;
            Seconds = seconds;
            WaitForDfu = waitForDfu;
        }
    }

    internal sealed class Guide
    {
        internal readonly string Model, Setup, Check, Restart;
        internal readonly Step[] Steps;

        internal Guide(string model, string setup, string check, string restart, params Step[] steps)
        {
            Model = model;
            Setup = setup;
            Check = check;
            Restart = restart;
            Steps = steps;
        }

        public override string ToString() { return Model; }
    }

    internal static class Guides
    {
        internal const string MobileSource = "https://www.ifixit.com/News/41428/everything-you-need-to-know-about-dfu-mode-for-ios-devices";
        internal const string MacSource = "https://support.apple.com/en-us/108900";
        internal const string PortSource = "https://support.apple.com/en-us/120694";
        private const string MobileSetup = "Connect one unlocked device using a USB data cable. Select Start guide to prepare Recovery Mode.";
        private const string MobileCheck = "Release any buttons you’re still holding. The device screen should stay black.";
        private const string MacCheck = "The affected Mac should have a blank screen. Look for Mac DFU Mode in Finder on the host Mac. If Finder asks to allow the accessory, release any held keys and click Allow.";
        private const string MacSetup = "Connect the affected Mac's DFU port to a powered, online host Mac with macOS 14 or later. Use a USB-C data and charging cable. ";
        private const string MacKeys = "Tap Power, then immediately hold Power + left Control + left Option + right Shift on the built-in keyboard.";
        private const string MacRestart = "Disconnect the DFU cable. Hold Power for about 10 seconds, then release it. Press Power once to start the Mac.";

        internal static readonly string[] Families = { "iPhone", "iPad", "iPod touch", "Mac" };
        internal static readonly Guide[][] All = {
            new[] {
                Modern("iPhone 8 / X and later, including SE 2 and 3", "Side", "Volume Up", "Volume Down"),
                Legacy("iPhone 7 / 7 Plus", "Side", "Volume Down"),
                Legacy("iPhone 6s and earlier, including SE 1", "Power", "Home")
            },
            new[] {
                Modern("iPad without a Home button", "Top", "the volume button closest to Top", "the volume button farthest from Top"),
                Legacy("iPad with a Home button", "Top", "Home")
            },
            new[] {
                Legacy("iPod touch (7th generation)", "Top", "Volume Down"),
                Legacy("iPod touch (6th generation and earlier)", "Top", "Home")
            },
            new[] {
                Laptop("Mac laptop with Apple silicon", true),
                Laptop("Mac laptop with Apple T2 Security Chip", false),
                new Guide("Mac desktop with Apple silicon or T2",
                    MacSetup + "Unplug the affected Mac from power. Keep the USB-C cable connected.", MacCheck, MacRestart,
                    new Step("Hold Power and reconnect power",
                        "Hold Power on the affected Mac. Reconnect its power cord when this countdown begins and keep holding Power. Release when Finder shows DFU or asks to connect.",
                        null, "Up to 10 s", 10),
                    new Step("Release Power", MacCheck, null, "Check Finder"))
            }
        };

        private static Guide Modern(string model, string power, string firstVolume, string secondVolume)
        {
            string secondLabel = power == "Top" ? "the farther volume button" : secondVolume;
            return new Guide(model, MobileSetup, MobileCheck,
                "Quickly tap " + firstVolume + ", then " + secondVolume + ". Hold " + power + " until the Apple logo appears, then release it.",
                new Step("Wait for the screen to go black",
                    "Quickly tap " + firstVolume + ", then " + secondVolume + ". Hold " + power + ". When the screen goes black, add " + secondLabel + " and start the timer.",
                    "Screen is black", "Screen cue"),
                new Step("Hold " + power + " + " + (power == "Top" ? "farther Volume" : secondVolume),
                    "Keep both buttons pressed until the timer ends. Then release only " + power + ".",
                    null, "5 s", 5),
                DetectDfu(power, secondLabel));
        }

        private static Guide Legacy(string model, string power, string second)
        {
            return new Guide(model, MobileSetup, MobileCheck,
                "Hold " + power + " and " + second + " together until the Apple logo appears, then release both.",
                new Step("Hold " + power + " + " + second,
                    "Press both buttons together at the start of this countdown. At the end, release only " + power + ".",
                    null, "8 s", 8),
                DetectDfu(power, second));
        }

        private static Step DetectDfu(string released, string held)
        {
            return new Step("Release " + released + " only",
                "Keep holding " + held + ". Release it when Windows detects DFU or the timer reaches zero.",
                null, "Up to 10 s", 10, waitForDfu: true);
        }

        private static Guide Laptop(string model, bool appleSilicon)
        {
            var steps = new List<Step>();
            steps.Add(new Step("Tap Power, then hold all four keys",
                MacKeys + (appleSilicon ? "" : " Release when Finder shows DFU or asks to connect."),
                null, appleSilicon ? "About 10 s" : "About 3 s", appleSilicon ? 10 : 3));
            if (appleSilicon)
                steps.Add(new Step("Release the three keys. Hold Power.",
                    "Keep holding Power until Finder shows DFU or asks to connect. Then release it.",
                    null, "Up to 10 s", 10));
            steps.Add(new Step("Release all keys", MacCheck, null, "Check Finder"));
            return new Guide(model, MacSetup + "Connect the affected Mac to power, then shut it down.", MacCheck, MacRestart, steps.ToArray());
        }
    }

    internal enum UsbMode { None, Connected, Dfu, Recovery, Unavailable }

    internal static class Usb
    {
        private const uint PresentUsb = 0x100 | 0x1;

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint length, uint flags);

        internal static UsbMode Read()
        {
            // A hotplug can change the size between the two calls.
            for (int attempt = 0; attempt < 2; attempt++)
            {
                uint length;
                if (CM_Get_Device_ID_List_SizeW(out length, "USB", PresentUsb) != 0 || length == 0)
                    continue;
                var buffer = new char[length];
                if (CM_Get_Device_ID_ListW("USB", buffer, length, PresentUsb) == 0)
                    return Classify(new string(buffer).Split('\0'));
            }
            return UsbMode.Unavailable;
        }

        internal static UsbMode Classify(IEnumerable<string> ids)
        {
            var mode = UsbMode.None;
            const string prefix = @"USB\VID_05AC&PID_";
            foreach (string id in ids)
            {
                if (!id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                    id.Length <= prefix.Length + 4 ||
                    (id[prefix.Length + 4] != '\\' && id[prefix.Length + 4] != '&'))
                    continue;
                string product = id.Substring(prefix.Length, 4);
                if (product == "1227")
                    return UsbMode.Dfu;
                if (product == "1280" || product == "1281" || product == "1282" || product == "1283")
                    mode = UsbMode.Recovery;
                int number;
                if (mode == UsbMode.None &&
                    int.TryParse(product, System.Globalization.NumberStyles.HexNumber, null, out number) &&
                    number >= 0x1290 && number <= 0x12AF)
                    mode = UsbMode.Connected;
            }
            return mode;
        }
    }
}

