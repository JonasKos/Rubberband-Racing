using System.Collections.Generic;
using NUnit.Framework;
using RubberbandRacing.Audio;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Tests
{
    public class AudioSynthTests
    {
        [TestCase("Slipstream", 120f)]
        [TestCase("Podium", 9.375f)]
        public void Score_IsStereoAndKeepsTheArrangementLength(string name, float seconds)
        {
            var clip = Resources.Load<AudioClip>("Score/" + name);
            Assert.IsNotNull(clip);
            Assert.AreEqual(2, clip.channels);
            Assert.AreEqual(seconds, clip.length, 0.005f);
            Assert.AreEqual(AudioClipLoadType.CompressedInMemory, clip.loadType);
        }

        [Test]
        public void Exhaust_FirstPulseCoincidesWithTheShiftAndDecays()
        {
            for (int seed = 200; seed < 206; seed++)
            {
                var clip = Sfx.CrackleData(seed);
                float attack = Synth.Rms(clip, 0, Synth.Rate / 25);
                Assert.Greater(attack, 0.04f);
                Assert.Less(Synth.Rms(clip, Synth.Rate / 10, Synth.Rate / 10), attack * 0.65f);
            }
        }

        /// <summary>Spectral centroid (Hz) via a naive DFT over a window, up to 6 kHz.</summary>
        static float Centroid(float[] d, int window = 4096)
        {
            double num = 0d, den = 0d;
            for (int k = 1; k < window / 2; k++)
            {
                float f = k * (float)Synth.Rate / window;
                if (f > 6000f) break;
                double re = 0d, im = 0d;
                for (int i = 0; i < window; i++)
                {
                    double a = 2d * System.Math.PI * k * i / window;
                    double w = 0.5 - 0.5 * System.Math.Cos(2d * System.Math.PI * i / window);
                    re += d[i] * w * System.Math.Cos(a);
                    im -= d[i] * w * System.Math.Sin(a);
                }
                double mag = System.Math.Sqrt(re * re + im * im);
                num += f * mag;
                den += mag;
            }
            return (float)(num / System.Math.Max(den, 1e-9));
        }

        [Test]
        public void Engine_LoopIsAWholeNumberOfCycles()
        {
            foreach (float rpm in new[] { 5000f, 7500f, 10000f, 12500f })
            {
                var d = EngineSynth.Make(rpm, true, 1);
                float cycles = d.Length / EngineSynth.CycleSamples(rpm);
                // The real cycle is stretched by at most half a cycle over the loop: pitch error < 1 %.
                Assert.Less(Mathf.Abs(cycles - Mathf.Round(cycles)) / cycles, 0.01f, $"rpm {rpm}");
                Assert.That(d.Length, Is.InRange(Synth.Rate * 0.9f, Synth.Rate * 1.1f));
            }
        }

        [Test]
        public void Engine_LoopSeamIsSmooth()
        {
            foreach (bool on in new[] { true, false })
            {
                var d = EngineSynth.Make(7500f, on, 3);
                float maxStep = 0f;
                for (int i = 1; i < d.Length; i++) maxStep = Mathf.Max(maxStep, Mathf.Abs(d[i] - d[i - 1]));
                float seam = Mathf.Abs(d[0] - d[d.Length - 1]);
                Assert.LessOrEqual(seam, maxStep * 1.01f, "the jump across the loop seam is no bigger than inside the loop");
                Assert.IsFalse(float.IsNaN(Synth.Rms(d)));
                Assert.Greater(Synth.Rms(d), 0.05f);
            }
        }

        [Test]
        public void Engine_IsDeeperThanTheOldV10()
        {
            // M6a's engine fired at 750 Hz and was found too high-pitched. The V6 voice should sit much lower.
            var d = EngineSynth.Make(10000f, true, 1);
            float c = Centroid(d);
            Assert.Less(c, 900f, $"spectral centroid {c:0} Hz");
            Assert.Less(EngineSynth.FiringHz(10000f), 750f);
        }

        static float HighFrequencyShare(float[] d)
        {
            var hp = (float[])d.Clone();
            Synth.FilterLoop(hp, Synth.Biquad.HighPass(2500f));
            Synth.FilterLoop(hp, Synth.Biquad.HighPass(2500f));
            return Synth.Rms(hp) / Mathf.Max(Synth.Rms(d), 1e-6f);
        }

        [Test]
        public void ContinuousEngineLayers_HaveNoHighWhine()
        {
            // M6b feedback: a high squeal hid in the engine. The layers that play all the time must stay dark.
            Assert.Less(HighFrequencyShare(EngineSynth.Make(12500f, true, 1)), 0.1f, "engine on-load");
            Assert.Less(HighFrequencyShare(EngineSynth.Make(12500f, false, 1)), 0.1f, "engine off-load");
            Assert.Less(HighFrequencyShare(EngineSynth.Turbo(5)), 0.2f, "turbo");
        }

        [Test]
        public void NoiseBeds_AreLongDarkAndSeamless()
        {
            // M6b feedback: a 1 s wind loop with a 2 Hz swell sounded like rubbing on a carpet.
            foreach (var (name, d) in new[] { ("wind", Sfx.WindData()), ("breeze", Sfx.BreezeData()), ("room", Sfx.RoomToneData()) })
            {
                Assert.GreaterOrEqual(d.Length, Synth.Rate * 5, name + " loop too short (repeats audibly)");
                Assert.Less(HighFrequencyShare(d), 0.05f, name);
                float maxStep = 0f;
                for (int i = 1; i < d.Length; i++) maxStep = Mathf.Max(maxStep, Mathf.Abs(d[i] - d[i - 1]));
                Assert.LessOrEqual(Mathf.Abs(d[0] - d[d.Length - 1]), maxStep * 1.01f, name + " seam");
            }
        }

        [Test]
        public void Crowd_IsALongSeamlessMurmur()
        {
            var d = Sfx.CrowdData();
            Assert.GreaterOrEqual(d.Length, Synth.Rate * 6, "loop too short (repeats audibly)");
            float maxStep = 0f;
            for (int i = 1; i < d.Length; i++) maxStep = Mathf.Max(maxStep, Mathf.Abs(d[i] - d[i - 1]));
            Assert.LessOrEqual(Mathf.Abs(d[0] - d[d.Length - 1]), maxStep * 1.01f, "seam");
            // It murmurs: the loudness of 50 ms windows varies (a plain hiss would be flat).
            int w = Synth.Rate / 20;
            var levels = new List<float>();
            for (int i = 0; i + w <= d.Length; i += w) levels.Add(Synth.Rms(d, i, w));
            float mean = 0f;
            foreach (var l in levels) mean += l;
            mean /= levels.Count;
            float sq = 0f;
            foreach (var l in levels) sq += (l - mean) * (l - mean);
            Assert.Greater(Mathf.Sqrt(sq / levels.Count) / mean, 0.06f, "chatter, not a flat hiss");
        }

        [Test]
        public void Sfx_GeneratorsAreFiniteAndNotSilent()
        {
            var all = new Dictionary<string, float[]>
            {
                ["scrub"] = Sfx.ScrubData(), ["squeal"] = Sfx.SquealData(), ["grass"] = Sfx.GrassData(),
                ["kerb"] = Sfx.KerbData(), ["wind"] = Sfx.WindData(), ["scrape"] = Sfx.ScrapeData(),
                ["crackle"] = Sfx.CrackleData(1), ["blowoff"] = Sfx.BlowOffData(), ["thud"] = Sfx.ThudData(),
                ["crunch"] = Sfx.CrunchData(), ["beep"] = Sfx.LightBeepData(), ["out"] = Sfx.LightsOutData(),
                ["tick"] = Sfx.TickData(false), ["click"] = Sfx.ClickData(), ["vote"] = Sfx.VoteData(),
                ["room"] = Sfx.RoomToneData(), ["bird"] = Sfx.BirdData(5), ["turbo"] = EngineSynth.Turbo(1), ["crowd"] = Sfx.CrowdData(),
            };
            foreach (var kv in all)
            {
                float rms = Synth.Rms(kv.Value);
                Assert.IsFalse(float.IsNaN(rms) || float.IsInfinity(rms), kv.Key);
                Assert.Greater(rms, 0.005f, kv.Key);
                foreach (var v in kv.Value) Assert.LessOrEqual(Mathf.Abs(v), 1f, kv.Key);
            }
        }

        [Test]
        public void KerbMap_FindsKerbsOnCornersOnly()
        {
            // A rounded rectangle: 300 m straights joined by 60 m-radius corners (kerbed), clockwise.
            var pts = new List<Vector3>();
            void Arc(Vector2 c, float a0)
            {
                for (int i = 0; i < 30; i++)
                {
                    float a = a0 - i / 30f * Mathf.PI * 0.5f;
                    pts.Add(new Vector3(c.x + Mathf.Cos(a) * 60f, 0f, c.y + Mathf.Sin(a) * 60f));
                }
            }
            Arc(new Vector2(150f, 150f), Mathf.PI * 0.5f);
            Arc(new Vector2(150f, -150f), 0f);
            Arc(new Vector2(-150f, -150f), -Mathf.PI * 0.5f);
            Arc(new Vector2(-150f, 150f), Mathf.PI);
            var t = TrackSamples.FromPolyline(pts, 2f);
            const float width = 14f;
            var map = new KerbMap(t, width);
            Assert.Greater(map.SegmentCount, 0);

            // Corner of the top-right arc, at 45°: on the kerb at the outer edge, not in the road's middle.
            Vector2 c = new Vector2(150f, 150f), dir = new Vector2(1f, 1f).normalized;
            Vector3 P(float radius) => new Vector3(c.x + dir.x * radius, 0f, c.y + dir.y * radius);
            Assert.IsTrue(map.IsOnKerb(P(60f + width * 0.5f + 0.6f)), "outer kerb");
            Assert.IsTrue(map.IsOnKerb(P(60f - width * 0.5f - 0.6f)), "inner kerb");
            Assert.IsFalse(map.IsOnKerb(P(60f)), "middle of the road");
            Assert.IsFalse(map.IsOnKerb(P(60f + width * 0.5f + 5f)), "out on the grass");
            Assert.IsFalse(map.IsOnKerb(P(60f + width * 0.5f + 0.6f) + Vector3.up * 8f), "a bridge above");
            // Middle of the top straight: no kerbs.
            Assert.IsFalse(map.IsOnKerb(new Vector3(0f, 0f, 210f + width * 0.5f + 0.6f)), "straight");
        }

        [Test]
        public void Mix_SnapshotsBlend()
        {
            Mix.SetSnapshot(Snapshot.Floor, 0f);
            Assert.AreEqual(0f, Mix.SnapshotLevel(Bus.Engines));
            Mix.SetSnapshot(Snapshot.Dive, 4f);
            Mix.Tick(2f);
            Assert.AreEqual(0.5f, Mix.SnapshotLevel(Bus.Engines), 1e-4f);
            Mix.Tick(10f);
            Assert.AreEqual(1f, Mix.SnapshotLevel(Bus.Engines), 1e-4f);
            Assert.AreEqual(0f, Mix.SnapshotLevel(Bus.Room), 1e-4f);
            Mix.SetSnapshot(Snapshot.Floor, 0f);
        }
    }
}
