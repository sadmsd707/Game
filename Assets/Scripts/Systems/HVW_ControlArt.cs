using UnityEngine;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Anti-aliased procedural 2D SDF sprite generator for crisp HUD controls:
    /// realistic steering wheel, ribbed ACC & STOP pedals, and metallic gear gate pills.
    /// Cached statically so textures allocate once per session.
    /// </summary>
    public static class HVW_ControlArt
    {
        private static Sprite _steeringWheelSprite;
        private static Sprite _accelPedalSprite;
        private static Sprite _brakePedalSprite;
        private static Sprite _gearPanelSprite;
        private static Sprite _pillWhiteSprite;
        private static Sprite _digitalLcdSprite;

        public static Sprite GetSteeringWheelSprite()
        {
            if (_steeringWheelSprite != null) return _steeringWheelSprite;

            const int size = 256;
            var tex = NewHudTexture("HVW_Spr_SteeringWheel", size, size);
            var pixels = new Color32[size * size];

            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f - half) / half; // [-1, 1]
                    float ny = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float ang = Mathf.Atan2(ny, nx) * Mathf.Rad2Deg; // [-180, 180], +90 is 12 o'clock

                    Color col = new Color(0f, 0f, 0f, 0f);

                    // Soft dark shadow halo behind rim for readability against bright sky/asphalt
                    float shadowAlpha = SmoothBand(r, 0.72f, 0.99f, 0.04f) * 0.35f;
                    col = BlendOver(col, new Color(0.02f, 0.03f, 0.05f, shadowAlpha));

                    // Three sculpted brushed-metal spokes (left 190°, right -10°, bottom 270°)
                    bool inLeftSpoke  = r > 0.18f && r < 0.80f && AngleDiff(ang, 192f) < (14f - r * 5f);
                    bool inRightSpoke = r > 0.18f && r < 0.80f && AngleDiff(ang, -12f) < (14f - r * 5f);
                    bool inBotSpoke   = r > 0.18f && r < 0.80f && AngleDiff(ang, -90f) < (15f - r * 5f);
                    if (inLeftSpoke || inRightSpoke || inBotSpoke)
                    {
                        float shade = 0.28f + 0.14f * ny + 0.08f * (1f - r);
                        Color spokeCol = new Color(shade * 0.92f, shade * 0.96f, shade * 1.04f, 0.98f);
                        // Bright upper edge highlight on horizontal spokes
                        if ((inLeftSpoke || inRightSpoke) && ny > -0.04f && ny < 0.04f)
                            spokeCol = Color.Lerp(spokeCol, new Color(0.65f, 0.70f, 0.78f, 1f), 0.35f);
                        col = BlendOver(col, spokeCol);
                    }

                    // Ergonomic thumb bolster bumps around 10 o'clock (145°) & 2 o'clock (35°)
                    float thumbMask = Mathf.Max(
                        Mathf.Clamp01(1f - AngleDiff(ang, 145f) / 14f),
                        Mathf.Clamp01(1f - AngleDiff(ang, 35f) / 14f));
                    float rimInner = 0.75f - 0.032f * thumbMask;
                    float rimOuter = 0.93f;
                    float rimAlpha = SmoothBand(r, rimInner, rimOuter, 0.018f);

                    if (rimAlpha > 0.001f)
                    {
                        float rimCenter = (rimInner + rimOuter) * 0.5f;
                        float tubeProfile = Mathf.Cos(Mathf.Clamp01(Mathf.Abs(r - rimCenter) / ((rimOuter - rimInner) * 0.5f)) * Mathf.PI * 0.5f);
                        float spec = Mathf.Clamp01(0.55f + 0.45f * (ny * 0.8f - nx * 0.4f));

                        // Perforated dark charcoal steering grip
                        bool pore = ((x + y) % 5 == 0) && (x % 3 == 0);
                        Color leather = new Color(0.10f, 0.12f, 0.15f, 1f) * (pore ? 0.82f : 1f);
                        leather += new Color(0.15f, 0.17f, 0.21f, 0f) * (tubeProfile * spec);

                        // Inner metallic trim ring
                        if (r < rimInner + 0.018f)
                            leather = Color.Lerp(leather, new Color(0.52f, 0.56f, 0.62f, 1f), 0.65f);

                        // Top 12-o'clock orange-red alignment stripe
                        if (AngleDiff(ang, 90f) < 9.5f)
                        {
                            float stripeEdge = Mathf.Clamp01(1f - (AngleDiff(ang, 90f) - 7.5f) / 2f);
                            Color raceBand = new Color(0.95f, 0.30f, 0.12f, 1f) * (0.75f + 0.35f * tubeProfile);
                            leather = Color.Lerp(leather, raceBand, stripeEdge);
                        }

                        leather.a = rimAlpha;
                        col = BlendOver(col, leather);
                    }

                    // Center horn hub
                    float hubAlpha = SmoothLessThan(r, 0.255f, 0.018f);
                    if (hubAlpha > 0.001f)
                    {
                        float bevel = Mathf.Clamp01(1f - r / 0.255f);
                        Color hubCol = new Color(0.14f, 0.16f, 0.20f, 1f)
                                     + new Color(0.10f, 0.11f, 0.14f, 0f) * (bevel * 0.6f + ny * 0.5f);

                        // Chrome outer hub ring
                        if (r > 0.205f && r < 0.238f)
                            hubCol = new Color(0.72f, 0.76f, 0.82f, 1f);

                        // Horizontal center emblem accent
                        if (Mathf.Abs(ny) < 0.025f && Mathf.Abs(nx) < 0.12f)
                            hubCol = new Color(0.82f, 0.86f, 0.92f, 1f);

                        hubCol.a = hubAlpha;
                        col = BlendOver(col, hubCol);
                    }

                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            _steeringWheelSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _steeringWheelSprite;
        }

        public static Sprite GetAccelPedalSprite()
        {
            if (_accelPedalSprite != null) return _accelPedalSprite;
            _accelPedalSprite = CreatePedalTexture("HVW_Spr_AccPedal", 144, 240,
                new Color(0.14f, 0.82f, 0.42f, 1f), isBrake: false);
            return _accelPedalSprite;
        }

        public static Sprite GetBrakePedalSprite()
        {
            if (_brakePedalSprite != null) return _brakePedalSprite;
            _brakePedalSprite = CreatePedalTexture("HVW_Spr_StopPedal", 160, 200,
                new Color(0.92f, 0.24f, 0.22f, 1f), isBrake: true);
            return _brakePedalSprite;
        }

        public static Sprite GetGearPanelSprite()
        {
            if (_gearPanelSprite != null) return _gearPanelSprite;
            _gearPanelSprite = CreateRoundedRectSprite("HVW_Spr_GearGate", 128, 224, 18f,
                new Color(0.08f, 0.10f, 0.13f, 0.94f),
                new Color(0.32f, 0.38f, 0.46f, 0.95f), 2.5f);
            return _gearPanelSprite;
        }

        public static Sprite GetPillSprite()
        {
            if (_pillWhiteSprite != null) return _pillWhiteSprite;
            // Neutral white fill so Image.color cleanly tints active/inactive states
            _pillWhiteSprite = CreateRoundedRectSprite("HVW_Spr_Pill", 128, 64, 12f,
                new Color(1f, 1f, 1f, 1f),
                new Color(0.85f, 0.90f, 0.96f, 0.85f), 2f);
            return _pillWhiteSprite;
        }

        private static Sprite CreatePedalTexture(string name, int w, int h, Color accent, bool isBrake)
        {
            var tex = NewHudTexture(name, w, h);
            var pixels = new Color32[w * h];
            float corner = 18f;

            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h; // [0..1] bottom to top
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f) / w;
                    float sd = RoundedBoxSDF(x + 0.5f - w * 0.5f, y + 0.5f - h * 0.5f, w * 0.5f - 3f, h * 0.5f - 3f, corner);

                    if (sd > 1.5f)
                    {
                        pixels[y * w + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float aa = Mathf.Clamp01(1f - sd / 1.5f);
                    // Metallic outer bezel -> recessed brushed pedal plate
                    Color c;
                    if (sd > -4.5f)
                    {
                        c = Color.Lerp(new Color(0.24f, 0.28f, 0.34f, 1f), accent, 0.55f + 0.25f * ny);
                    }
                    else
                    {
                        float baseShade = 0.14f + 0.09f * ny;
                        c = new Color(baseShade, baseShade * 1.04f, baseShade * 1.12f, 0.98f);

                        // Inner metallic tread plate margin
                        if (nx > 0.14f && nx < 0.86f && ny > 0.12f && ny < 0.88f)
                        {
                            float patternCoord = isBrake ? ny * 11f : (ny * 10f - nx * 1.8f);
                            float groove = Mathf.Sin(patternCoord * Mathf.PI * 2f);
                            if (groove > 0.25f)
                            {
                                c = new Color(0.06f, 0.07f, 0.09f, 1f); // Recessed rubber tread channel
                            }
                            else
                            {
                                c = Color.Lerp(c, new Color(0.32f, 0.36f, 0.42f, 1f), 0.35f * ny);
                            }
                        }

                        // Subtle colored glow bar at top edge of pedal
                        if (ny > 0.86f && ny < 0.93f && nx > 0.20f && nx < 0.80f)
                        {
                            c = Color.Lerp(c, accent, 0.88f);
                        }
                    }

                    c.a *= aa;
                    pixels[y * w + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateRoundedRectSprite(string name, int w, int h, float radius, Color fill, Color border, float borderPx)
        {
            var tex = NewHudTexture(name, w, h);
            var pixels = new Color32[w * h];

            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    float sd = RoundedBoxSDF(x + 0.5f - w * 0.5f, y + 0.5f - h * 0.5f, w * 0.5f - 2f, h * 0.5f - 2f, radius);
                    if (sd > 1.5f)
                    {
                        pixels[y * w + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    float aa = Mathf.Clamp01(1f - sd / 1.5f);
                    Color baseFill = fill * (0.88f + 0.16f * ny);
                    baseFill.a = fill.a;

                    Color c = (sd > -borderPx) ? Color.Lerp(baseFill, border, 0.75f) : baseFill;
                    c.a *= aa;
                    pixels[y * w + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite GetDigitalLcdSprite()
        {
            if (_digitalLcdSprite != null) return _digitalLcdSprite;
            _digitalLcdSprite = CreateRoundedRectSprite("HVW_Spr_DigitalLCD", 160, 96, 12f,
                new Color(0.05f, 0.14f, 0.07f, 0.94f), new Color(0.24f, 0.74f, 0.34f, 0.92f), 2.5f);
            return _digitalLcdSprite;
        }

        private static Texture2D NewHudTexture(string name, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            return tex;
        }

        private static float RoundedBoxSDF(float px, float py, float bx, float by, float r)
        {
            float dx = Mathf.Abs(px) - bx + r;
            float dy = Mathf.Abs(py) - by + r;
            float ox = Mathf.Max(dx, 0f);
            float oy = Mathf.Max(dy, 0f);
            return Mathf.Min(Mathf.Max(dx, dy), 0f) + Mathf.Sqrt(ox * ox + oy * oy) - r;
        }

        private static float AngleDiff(float a, float b)
        {
            return Mathf.Abs(Mathf.DeltaAngle(a, b));
        }

        private static float SmoothLessThan(float v, float edge, float feather)
        {
            return Mathf.Clamp01((edge + feather - v) / (2f * feather));
        }

        private static float SmoothBand(float v, float inner, float outer, float feather)
        {
            float up   = Mathf.Clamp01((v - (inner - feather)) / (2f * feather));
            float down = Mathf.Clamp01(((outer + feather) - v) / (2f * feather));
            return up * down;
        }

        private static Color BlendOver(Color dst, Color src)
        {
            float outA = src.a + dst.a * (1f - src.a);
            if (outA < 0.0001f) return new Color(0f, 0f, 0f, 0f);
            float r = (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA;
            float g = (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA;
            float b = (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA;
            return new Color(r, g, b, outA);
        }
    }
}
