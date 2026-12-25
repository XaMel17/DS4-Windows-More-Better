using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        // No test listens to what the PC plays.
        class FakeSound : GameSound
        {
            public volatile bool Asked;
            public volatile int Program;
            public volatile float Low, High;
            public Exception Broken;
            public bool All;
            public override bool Wanted { get { return Asked; } set { Asked = value; } }
            public override int Heard { get { return Program; } }
            public override double Deep { get { return Low; } }
            public override double Sharp { get { return High; } }
            public override bool Whole { get { return All; } }
            public override Exception Failure { get { return Broken; } }
        }

        class FakeTap : ISoundTap
        {
            public int Program;
            public Func<float[]> Next;
            public volatile bool Gone, Broken;
            public bool Whole { get; set; }
            public bool Read(int ms, Action<float[], int, int> take)
            {
                Thread.Sleep(5);
                if (Broken) throw new COMException("unplugged (simulated)");
                var s = Next == null ? null : Next();
                if (s == null) return false;
                take(s, s.Length, 1);
                return true;
            }
            public void Dispose() { Gone = true; }
        }

        static void SoundFelt(string folder)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Action<string, Action> part = (name, run) => { clock.Restart(); run(); report.Add("      " + name + ": " + clock.ElapsedMilliseconds + " ms"); File.WriteAllLines(Path.Combine(folder, "parts.txt"), report); };
            part("levels", SoundLogic);
            part("choice of the game", SoundLoop);
            part("motors", SoundMix);
            part("for real", SoundReal);
            part("window", () => SoundWindow(folder));
        }

        static float[] Play(double ms, Func<double, double> at) { return Enumerable.Range(0, (int)(ms * SoundSense.Rate / 1000)).Select(i => (float)at(i / (double)SoundSense.Rate)).ToArray(); }

        // The highest levels while it plays, and those at the end.
        static double[] Feel(SoundSense s, float[] sound)
        {
            double deep = 0, sharp = 0;
            for (int i = 0; i < sound.Length; i += 480)
            {
                var part = new float[Math.Min(480, sound.Length - i)];
                Array.Copy(sound, i, part, 0, part.Length);
                s.Add(part, part.Length, 1);
                deep = Math.Max(deep, s.Deep); sharp = Math.Max(sharp, s.Sharp);
            }
            return new[] { deep, sharp, s.Deep, s.Sharp };
        }

        static void SoundLogic()
        {
            var set = new SoundSettings { On = true };
            Check(set.Motor(0) == 0 && set.Motor(.3) == 0 && set.Motor(1) == 255 && set.Motor(.7) > set.Motor(.5) && set.Motor(.5) > 24, "levels: nothing for a small sound, everything for the biggest one: " + set.Motor(.5) + ", " + set.Motor(.7));
            Check(new SoundSettings { Small = 100 }.Motor(.15) > 0 && new SoundSettings { Small = 0 }.Motor(.55) == 0 && new SoundSettings { Power = 50 }.Motor(1) < 145, "levels: both sliders");
            var bad = new SoundSettings { Power = 9999, Small = -5 };
            bad.Repair();
            Check(bad.Power == 200 && bad.Small == 0 && new SoundSettings().IsDefault() && !set.IsDefault(), "settings from a file stay within bounds");
            Check(Config.Parse("{\"HideRealController\":true,\"Profiles\":[{\"Name\":\"One\"}]}").Profile.Sound.IsDefault(), "settings of the last version: off");

            var random = new Random(5);
            Func<double, double> hum = t => .5 * Math.Sin(2 * Math.PI * 50 * t), noise = t => .5 * (random.NextDouble() * 2 - 1);
            Func<double, double> voice = t => (.10 * Math.Sin(2 * Math.PI * 130 * t) + .12 * Math.Sin(2 * Math.PI * 260 * t) + .10 * Math.Sin(2 * Math.PI * 520 * t) + .06 * Math.Sin(2 * Math.PI * 1300 * t)) * (.6 + .4 * Math.Sin(2 * Math.PI * 4 * t));
            var s = new SoundSense();
            var quiet = Feel(s, new float[48000]);
            Check(quiet[0] == 0 && quiet[1] == 0, "silence: nothing");
            var boom = Feel(s, Play(300, t => .8 * Math.Sin(2 * Math.PI * 45 * t) * Math.Exp(-t / .15) + .3 * Math.Exp(-t / .05) * noise(t)));
            Check(boom[0] > .7, "an explosion: the strong motor: " + boom[0].ToString("0.00"));
            var after = Feel(s, new float[24000]);
            Check(after[2] < .02 && after[3] < .02, "and it ends with the sound");
            var shot = Feel(new SoundSense(), Play(300, t => t < .1 ? 0 : Math.Exp(-(t - .1) / .03) * noise(t) * 1.6));
            Check(shot[1] > .6 && shot[1] > shot[0], "a shot: the light motor: " + shot[1].ToString("0.00") + ", deep " + shot[0].ToString("0.00"));
            s = new SoundSense();
            Feel(s, Play(200, t => .8 * Math.Sin(2 * Math.PI * 45 * t)));
            Feel(s, new float[24000]);
            var talk = Feel(s, Play(2000, voice));
            Check(set.Motor(talk[0]) == 0 && set.Motor(talk[1]) < 60, "someone talks: hardly anything: " + talk[0].ToString("0.00") + ", " + talk[1].ToString("0.00"));
            double loud = Feel(new SoundSense(), Play(300, hum))[0], soft = Feel(new SoundSense(), Play(300, t => hum(t) / 6))[0];
            Check(Math.Abs(loud - soft) < .05, "the volume of the game changes nothing: " + loud.ToString("0.00") + ", " + soft.ToString("0.00"));
            s = new SoundSense();
            double low = Feel(s, Play(300, t => hum(t) / 5))[0];
            Feel(s, Play(60000, t => t % 5 < .2 ? hum(t) / 40 : 0));
            double lower = Feel(s, Play(300, t => hum(t) / 40))[0];
            Check(low > .9 && lower > .6, "a call that lowers the game, then a volume turned down: still felt: " + low.ToString("0.00") + ", " + lower.ToString("0.00"));
            s = new SoundSense();
            double starts = Feel(s, Play(200, hum))[0], lasts = Feel(s, Play(5000, hum))[2];
            Check(lasts < starts - .2 && lasts > .3, "an engine that goes on: felt less than when it starts: " + starts.ToString("0.00") + ", " + lasts.ToString("0.00"));
            s = new SoundSense();
            Feel(s, Enumerable.Repeat(float.NaN, 4800).ToArray());
            Check(Feel(s, Play(200, hum))[0] > .5, "a broken sound doesn't break what follows");
        }

        static void SoundLoop()
        {
            int front = 10;
            var taps = new List<FakeTap>();
            var next = Play(10, t => .6 * Math.Sin(2 * Math.PI * 50 * t));
            Exception refuse = null;
            using (var g = new GameSound { Front = () => front, Shell = () => 3, Own = 99, Open = id => { if (refuse != null) throw refuse; var t = new FakeTap { Program = id, Next = () => next }; lock (taps) taps.Add(t); return t; } })
            {
                Thread.Sleep(50);
                Check(taps.Count == 0 && g.Heard == 0, "nothing is listened to until it is asked");
                g.Wanted = true;
                Check(SpinWait.SpinUntil(() => g.Heard == 10 && g.Deep > .5, 4000), "the game in front is heard: " + g.Deep.ToString("0.00"));
                front = 99;
                Thread.Sleep(800);
                Check(g.Heard == 10 && g.Deep > 0 && taps.Count == 1, "in the window of the tool, the game is still felt, to try the settings");
                front = 3;
                Check(SpinWait.SpinUntil(() => g.Deep == 0, 1000) && g.Heard == 10, "on the desktop, nothing");
                front = 20;
                Thread.Sleep(200);
                front = 10;
                Thread.Sleep(700);
                Check(taps.Count == 1 && g.Deep > 0, "a window that only passes by isn't listened to");
                front = 20;
                Check(SpinWait.SpinUntil(() => g.Heard == 20 && taps.Count == 2, 4000) && taps[0].Gone, "another game: the first one is left");
                taps[1].Broken = true;
                Check(SpinWait.SpinUntil(() => taps[1].Gone && g.Deep < .01, 2000), "headphones unplugged: no problem");
                refuse = new COMException("not now (simulated)");
                front = 30;
                Check(SpinWait.SpinUntil(() => g.Failure != null, 6000) && g.Failure.Message.StartsWith("not now"), "a refusal of Windows is told");
                refuse = null;
                Check(SpinWait.SpinUntil(() => g.Failure == null && g.Heard == 30 && g.Deep > 0, 6000), "and it is tried again");
                g.Wanted = false;
                Check(taps.All(t => t.Gone) && g.Deep == 0 && g.Heard == 0, "no longer asked: nothing stays open");
            }
            Check(Work.TakeFailure() == null, "without an error");
        }

        static void SoundMix()
        {
            var pads = new FakePads();
            FakeOut made = null;
            var sound = new FakeSound();
            var on = new Profile { Sound = { On = true } };
            using (var host = new Host(on, pads, () => None, () => made = new FakeOut()) { Sound = sound })
            {
                pads.Now = With(Btn.A);
                sound.Low = 1;
                Check(WaitFor(() => pads.ShakeNow == 255), "the sound turns the strong motor: " + pads.ShakeNow);
                sound.Low = 0; sound.High = 1;
                Check(WaitFor(() => pads.ShakeNow == 255 * 256), "and the light one");
                made.Shake(100);
                Check(WaitFor(() => pads.ShakeNow == 100 + 255 * 256), "with the vibration of the game, the strongest one wins on each side: " + pads.ShakeNow);
                sound.High = 0;
                Check(WaitFor(() => pads.ShakeNow == 100 + 100 * 256), "the sound ends: that of the game stays");
                made.Shake(0);
                Check(WaitFor(() => pads.ShakeNow == 0), "and it ends too");
                sound.Low = 1;
                WaitFor(() => pads.ShakeNow == 255);
                host.SetProfile(new Profile());
                Check(WaitFor(() => pads.ShakeNow == 0), "another profile without it: it stops at once");
                made.Shake(50);
                Check(WaitFor(() => pads.ShakeNow == 50 + 50 * 256), "and the vibration of the game goes on as before");
                made.Shake(0);
                WaitFor(() => pads.ShakeNow == 0);
                host.SetProfile(on);
                pads.RumbleMs = 40;
                pads.Rumbles = 0;
                double worst = 0;
                var clock = new System.Diagnostics.Stopwatch();
                for (int i = 0; i < 20; i++)
                {
                    sound.Low = i % 2 == 0 ? .5f : 1;
                    Thread.Sleep(15);
                    var next = i % 2 == 0 ? With(Btn.B) : With(Btn.X);
                    clock.Restart();
                    pads.Now = next;
                    SpinWait.SpinUntil(() => made.Last.SameAs(next), 500);
                    worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
                }
                Check(pads.Rumbles > 3 && worst < 35, "a controller slow to vibrate never delays the buttons: " + worst.ToString("0.0") + " ms at worst, " + pads.Rumbles + " orders");
                pads.RumbleMs = 0;
                sound.Low = 0;
            }
            Check(pads.ShakeNow == 0, "stopped: the motors too");
            sound.Low = 1;
            using (var host = new Host(on, pads, () => None, () => made = new FakeOut(), true) { Sound = sound })
            {
                Thread.Sleep(80);
                Check(pads.ShakeNow == 0, "simple mode: the real controller is left to the game");
            }
        }

        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPlay { void GetBuffer(int frames, out IntPtr data); void ReleaseBuffer(int frames, int flags); }

        // For real, with a deep sound far too weak to be heard, played by this program.
        static void SoundReal()
        {
            const double weak = .0004;
            SoundTap.IAudioClient client;
            int size;
            IPlay play;
            try
            {
                client = SoundTap.OfAll();
                client.Initialize(0, 0x88000000, 2000000, 0, SoundTap.Format(), IntPtr.Zero);
                client.GetBufferSize(out size);
                var id = typeof(IPlay).GUID;
                object service;
                client.GetService(ref id, out service);
                play = (IPlay)service;
            }
            catch (COMException e) { report.Add("skip  no sound on this PC: " + e.Message); return; }
            long at = 0;
            Action fill = () =>
            {
                int waiting;
                client.GetCurrentPadding(out waiting);
                int n = size - waiting;
                if (n <= 0) return;
                IntPtr data;
                play.GetBuffer(n, out data);
                var s = new float[n * 2];
                for (int i = 0; i < n; i++) s[2 * i] = s[2 * i + 1] = (float)(weak * Math.Sin(2 * Math.PI * 50 * (at + i) / SoundSense.Rate));
                at += n;
                Marshal.Copy(s, 0, data, s.Length);
                play.ReleaseBuffer(n, 0);
            };
            fill();
            client.Start();
            var got = new List<float>();
            bool whole;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using (var tap = new SoundTap(System.Diagnostics.Process.GetCurrentProcess().Id))
            {
                report.Add("      open in " + watch.ElapsedMilliseconds + " ms");
                whole = tap.Whole;
                while (watch.ElapsedMilliseconds < 1500) { fill(); tap.Read(20, (s, n, c) => { for (int i = 0; i < n; i++) got.Add(s[i * c]); }); }
            }
            // The same through the thread of the tool, as when a game is in front.
            using (var g = new GameSound { Front = () => System.Diagnostics.Process.GetCurrentProcess().Id, Own = -1 })
            {
                g.Wanted = true;
                float most = 0;
                for (watch.Restart(); watch.ElapsedMilliseconds < 1000;) { fill(); Thread.Sleep(20); }
                var self = System.Diagnostics.Process.GetCurrentProcess();
                var before = self.TotalProcessorTime;
                for (watch.Restart(); watch.ElapsedMilliseconds < 2000;) { fill(); most = Math.Max(most, (float)g.Deep); Thread.Sleep(20); }
                self.Refresh();
                report.Add("      processor: " + ((self.TotalProcessorTime - before).TotalMilliseconds / 20 / Environment.ProcessorCount).ToString("0.00") + "% while listening");
                Check(g.Failure == null && !g.Whole && g.Heard == self.Id && most > .0003 && most < .01, "from the front window to the level, for real: " + most.ToString("0.0000"));
            }
            client.Stop();
            Check(!whole, "Windows gives the sound of a single program");
            // How much of what was heard is the note that was played. Windows gives it after the volume.
            var part = got.Skip(got.Count / 3).Take(24000).ToList();
            double sin = 0, cos = 0, all = 0;
            for (int i = 0; i < part.Count; i++) { double turn = 2 * Math.PI * 50 * i / SoundSense.Rate; sin += part[i] * Math.Sin(turn); cos += part[i] * Math.Cos(turn); all += part[i] * (double)part[i]; }
            double note = (sin * sin + cos * cos) * 2 / part.Count;
            Check(part.Count == 24000 && all > 0 && note / all > .9, "only this program is heard, whatever the PC plays: " + (note / all * 100).ToString("0") + "% of it, " + (Math.Sqrt(2 * all / part.Count) / weak).ToString("0.000") + " of its strength");
            int desktop = System.Diagnostics.Process.GetProcessesByName("explorer").Select(p => p.Id).FirstOrDefault();
            if (desktop == 0) return;
            using (var tap = new SoundTap(desktop)) for (watch.Restart(); watch.ElapsedMilliseconds < 300;) tap.Read(20, (s, n, c) => { });
            Check(true, "a program that plays nothing: no error");
        }

        static void SoundWindow(string folder)
        {
            var work = Path.Combine(folder, "sound");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config { HideRealController = true };
            first.Profiles.Add(new Profile { Name = "Two" });
            first.Save(path);
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            var sound = new FakeSound();
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => id == 40 ? "Fortress" : "other", NewPad = kind => new FakeOut { Kind = kind }, NewSound = () => sound });
            var root = (FrameworkElement)w.Content;
            Func<string> says = () => Find<TextBlock>(root, "SoundState").Text;
            Click(Find<RadioButton>(root, "TabTriggers"));
            Pump(100);
            var box = Find<CheckBox>(root, "SoundOn");
            Check(box.IsChecked == false && !Find<FrameworkElement>(root, "SoundBox").IsVisible, "off, and only one line on the page");
            Click(box);
            Pump(60);
            Check(w.Config.Profile.Sound.On && Find<FrameworkElement>(root, "SoundBox").IsVisible && says() == "Click Start, then go to your game." && !sound.Asked, "on: two sliders, and what to do next: " + says());
            Check(Find<RadioButton>(root, "TabTriggers").Tag as string == "changed", "the tab shows that something is set");
            var ignored = w.StartAsync();
            Check(WaitFor(() => !w.Busy && sound.Asked, 8000), "started: the game is listened to");
            Click(Find<Button>(root, "SkipReplug"));
            Check(WaitFor(() => says() == "Go to your game: its sound will be felt."), says());
            sound.Program = 40;
            sound.Low = .8f;
            Check(WaitFor(() => says() == "Listening to Fortress."), "says which one: " + says());
            Find<Slider>(root, "SoundPower").Value = 60;
            Find<Slider>(root, "SoundSmall").Value = 70;
            pads.Now = With(Btn.A);
            Check(WaitFor(() => pads.ShakeNow % 256 == w.Config.Profile.Sound.Motor(.8)) && w.Config.Profile.Sound.Power == 60 && w.Config.Profile.Sound.Small == 70, "the sliders are followed at once: " + pads.ShakeNow % 256);
            pads.Now = new Pad();
            Find<ScrollViewer>(root, "TriggersPage").ScrollToEnd();
            Pump(100);
            Shoot(w, Path.Combine(folder, "1-on.png"));
            sound.All = true;
            Check(WaitFor(() => says().StartsWith("This version of Windows")), "an older Windows: said");
            sound.All = false;
            sound.Broken = new COMException("nothing to listen to");
            Check(WaitFor(() => says() == "The sound can't be heard: nothing to listen to"), "a problem: said here, the game goes on");
            sound.Broken = null;
            w.SwitchProfile(w.Config.Profiles[1], null);
            Check(WaitFor(() => !sound.Asked) && box.IsChecked == false && WaitFor(() => pads.ShakeNow == 0), "another profile without it: no longer listened to");
            w.SwitchProfile(w.Config.Profiles[0], null);
            Check(WaitFor(() => sound.Asked) && box.IsChecked == true && Find<Slider>(root, "SoundPower").Value == 60, "and back");
            w.SetMode(false).Wait(1);
            Check(WaitFor(() => !w.Busy && !sound.Asked && says().StartsWith("Waiting for"), 8000), "simple mode: it waits, and says so");
            foreach (var language in new[] { "fr", "de" }) { w.SetLanguage(language); Pump(80); Shoot(w, Path.Combine(folder, "2-" + language + ".png")); }
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.SetLanguage("en");
            w.StopAsync().Wait(1);
            WaitFor(() => !w.Busy);
            w.Close();
            Pump(50);
            Check(!sound.Asked && Config.Load(path).Profile.Sound.Power == 60, "closed: nothing is listened to, the settings are kept");
        }
    }
}
