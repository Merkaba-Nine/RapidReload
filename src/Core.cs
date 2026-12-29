using System;

namespace RapidReload
{
    /// <summary>Timing, drum motion and artwork. No game or Unity types, so it can be tested on its own.</summary>
    public static class Core
    {
        /// <summary>The magazine sizes that have their own speed settings, and what each starts with.</summary>
        public static readonly int[] Sizes = { 10, 20, 30, 45, 60, 100 };
        public static readonly float[] DefaultChange = { 0f, 0f, 0f, 10f, 20f, 50f };

        /// <summary>One click sets every timing. The first is what the mod starts with; none touch the look.</summary>
        public sealed class Preset
        {
            public readonly string Name, Hint;
            public readonly float Load, Unload;
            public readonly float[] Change, Starts;
            public Preset(string name, string hint, float load, float unload, float[] change, float[] starts)
            { Name = name; Hint = hint; Load = load; Unload = unload; Change = change; Starts = starts; }
        }

        public static readonly Preset[] Presets =
        {
            new Preset("STANDARD", "The timings the mod starts with.", 0.85f, 0.5f, DefaultChange, new float[6]),
            new Preset("REALISTIC", "Slower, and each round takes longer again once a magazine is 60% full.", 1f, 0.6f,
                new[] { -30f, -30f, -30f, -30f, -30f, -30f }, new[] { 60f, 60f, 60f, 60f, 60f, 60f }),
            new Preset("FAST", "About twice as quick as Standard.", 0.4f, 0.25f, DefaultChange, new float[6]),
        };

        /// <summary>Which of Sizes a magazine uses: the nearest, and the smaller one when it is halfway.</summary>
        public static int SizeIndex(int capacity)
        {
            int best = 0;
            for (int i = 1; i < Sizes.Length; i++)
                if (Math.Abs(Sizes[i] - capacity) < Math.Abs(Sizes[best] - capacity)) best = i;
            return best;
        }

        /// <summary>
        /// The delay of every round in one magazine. Rounds from a starting point onwards are quicker (or slower,
        /// for a negative change). A round's number is how many sit under it, so unloading changes the same rounds.
        /// </summary>
        public readonly struct Pace
        {
            public readonly int Capacity, Kick;          // Kick = first round that changes
            public readonly float Seconds, Change;       // Change = percent less time per round

            public Pace(int capacity, float seconds, float changePercent, float startPercent)
            {
                Capacity = capacity; Seconds = seconds; Change = changePercent;
                Kick = (int)Math.Ceiling(startPercent * capacity / 100f - 0.0001f);
            }

            /// <summary>Seconds for the round that has "under" rounds beneath it.</summary>
            public float Round(int under) => under < Kick || Change == 0f ? Seconds : Math.Max(0.03f, Seconds * (1f - Change / 100f));

            /// <summary>Seconds to get from one count to another, up or down.</summary>
            public float Between(int from, int to)
            {
                float sum = 0f;
                for (int i = Math.Min(from, to); i < Math.Max(from, to); i++) sum += Round(i);
                return sum;
            }

            public bool Same(Pace other) => Capacity == other.Capacity && Seconds == other.Seconds && Change == other.Change && Kick == other.Kick;
        }

        public static float Ease(float x) =>
            x < 0.5f ? 4f * x * x * x : 1f - MathF.Pow(-2f * x + 2f, 3f) / 2f;

        /// <summary>Where the drum is while one round moves.</summary>
        public readonly struct Pose
        {
            public readonly int Seated;    // bullets drawn fully seated: slots 0..Seated-1
            public readonly int Moving;    // slot whose bullet is moving, or -1
            public readonly float Amount;  // 0 = fully out, 1 = seated
            public readonly float Turn;    // slot position currently under the pointer

            /// <param name="count">rounds in the magazine now</param>
            /// <param name="f">progress of the current round, 0..1</param>
            /// <param name="active">false when nothing more will move</param>
            public Pose(int count, float f, bool unload, bool active)
            {
                f = Math.Clamp(f, 0f, 1f);
                float turn = Ease(Math.Min(1f, f / 0.35f));
                float move = Ease(Math.Max(0f, (f - 0.35f) / 0.65f));
                if (!active || (unload && count == 0))
                {
                    Seated = count; Moving = -1; Amount = 0f;
                    Turn = unload ? count : count - 1;
                }
                else if (unload)
                {
                    Seated = count - 1; Moving = count - 1; Amount = 1f - move; Turn = count - turn;
                }
                else
                {
                    Seated = count; Moving = count; Amount = move; Turn = count - 1 + turn;
                }
            }
        }

        // ---- Artwork: white or coloured RGBA pixels, bottom row first, as Unity expects ----

        private static byte[] Paint(int w, int h, Func<float, float, (float r, float g, float b, float a)> shade)
        {
            var px = new byte[w * h * 4];
            const int S = 4;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int j = 0; j < S; j++)
                        for (int i = 0; i < S; i++)
                        {
                            var c = shade(x + (i + 0.5f) / S, y + (j + 0.5f) / S);
                            r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                        }
                    int o = (y * w + x) * 4;
                    if (a <= 0f) continue;
                    px[o] = (byte)(r / a + 0.5f); px[o + 1] = (byte)(g / a + 0.5f); px[o + 2] = (byte)(b / a + 0.5f);
                    px[o + 3] = (byte)(255f * a / (S * S) + 0.5f);
                }
            return px;
        }

        public static byte[] Ring(int size, float thickness)
        {
            float c = size / 2f, outer = c - 1f, inner = thickness <= 0 ? -1f : outer - thickness;
            return Paint(size, size, (x, y) =>
            {
                float d = MathF.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                return (255, 255, 255, d <= outer && d >= inner ? 1 : 0);
            });
        }

        public static byte[] RoundedBox(int size, float radius) => Paint(size, size, (x, y) =>
        {
            float dx = Math.Max(0, Math.Max(radius - x, x - (size - radius)));
            float dy = Math.Max(0, Math.Max(radius - y, y - (size - radius)));
            return (255, 255, 255, dx * dx + dy * dy <= radius * radius ? 1 : 0);
        });

        /// <summary>A square with a clear margin, so that tiny rotated marks get smooth edges.</summary>
        public static byte[] Mark(int size) => Paint(size, size, (x, y) =>
        {
            float m = (size - size / MarkPad) / 2f;
            return (255, 255, 255, x >= m && x <= size - m && y >= m && y <= size - m ? 1 : 0);
        });

        /// <summary>How much larger the mark picture is than the square inside it.</summary>
        public const float MarkPad = 4f / 3f;

        /// <summary>Points up, at the bullet that is moving.</summary>
        public static byte[] Triangle(int size) => Paint(size, size, (x, y) =>
            (255, 255, 255, Math.Abs(x - size / 2f) <= (size - y) / 2f ? 1 : 0));

        /// <summary>One cartridge, tip up. The shape is 9 wide by 27 tall in drum units.</summary>
        public static byte[] Bullet(int w, int h) => Paint(w, h, (px, py) =>
        {
            float x = px / w * 9f - 4.5f, y = py / h * 27f;      // y: 0 = base, 16 = case mouth, 27 = tip
            if (y <= 16f)
            {
                if (y > 1.6f && y < 2.8f && Math.Abs(x) > 3.7f) return (0, 0, 0, 0);   // extractor groove
                if (y < 2.8f && y > 1.6f) return (140, 101, 45, 1);
                if (x < -1.8f) return (239, 217, 168, 1);
                return x > 2.9f ? (160, 117, 54, 1) : (201, 154, 78, 1);
            }
            float t = (y - 16f) / 11f, half = 4.1f * MathF.Sqrt(Math.Max(0f, 1f - t * t * (0.55f + 0.45f * t)));
            if (Math.Abs(x) > half) return (0, 0, 0, 0);
            return x < -half * 0.35f ? (212, 138, 108, 1) : x > half * 0.6f ? (143, 78, 54, 1) : (184, 105, 74, 1);
        });
    }
}
