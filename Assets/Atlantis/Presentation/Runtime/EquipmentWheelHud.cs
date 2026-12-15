using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    internal sealed class EquipmentWheelHud
    {
        private static readonly Color Navy = new(0.035f, 0.085f, 0.125f, 0.98f);
        private static readonly Color Tile = new(0.075f, 0.18f, 0.23f);
        private static readonly Color Border = new(0.17f, 0.35f, 0.39f);
        private static readonly Color Teal = new Color32(63, 208, 201, 255);
        private static readonly Color Sand = new Color32(238, 195, 121, 255);
        private static readonly Color TextColor = new Color32(224, 240, 242, 255);
        private static readonly Color Muted = new Color32(167, 196, 204, 255);
        private static readonly Color DimIcon = new(0.63f, 0.69f, 0.72f, 0.48f);
        private static readonly Color Shadow = new(0f, 0f, 0f, 0.9f);
        private static Texture2D circle;
        private GUIStyle label;
        private int previewSlot = -1;
        private string previewTarget;

        public void Close() => previewSlot = -1;

        public void Draw(PlayerInputReader input, ExcavationTool tool, DiverEquipment equipment, GameContent content)
        {
            int count = input.EquipmentSlotCount;
            int highlighted = input.HighlightedEquipmentSlot;
            EquipmentKind preview = tool.EquipmentSlotKind(highlighted);
            CreatureGrowthDefinition species = tool.EquipmentSlotSpecies(highlighted);
            if (previewSlot != highlighted)
            {
                previewSlot = highlighted;
                previewTarget = equipment?.WheelTargetHint(preview);
            }

            float s = Mathf.Min(Screen.height / 720f, Screen.width / 640f);
            Vector2 center = new(Screen.width * 0.5f, Screen.height * 0.5f - 15f * s);
            Paint(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture, new Color(0.014f, 0.036f, 0.067f, 0.56f));
            Disc(center, 562f * s, new Color(0.012f, 0.044f, 0.074f, 0.94f));
            Disc(center, 546f * s, Border);
            Disc(center, 542f * s, Navy);
            Disc(center, 370f * s, Border);
            Disc(center, 367f * s, Navy);

            Vector2 pointer = input.EquipmentWheelPointer;
            if (pointer.sqrMagnitude >= PlayerInputReader.EquipmentWheelDeadZone * PlayerInputReader.EquipmentWheelDeadZone)
            {
                Vector2 direction = new Vector2(pointer.x, -pointer.y).normalized;
                Vector2 tip = center + direction * (156f + 27f * pointer.magnitude) * s;
                DrawPointer(center, tip, s);
            }
            Disc(center, 304f * s, Border);
            Disc(center, 300f * s, new Color(0.025f, 0.065f, 0.105f));

            for (int slot = 0; slot < count; slot++)
            {
                Vector2 direction = PlayerInputReader.EquipmentSlotDirection(slot, count);
                Vector2 position = center + new Vector2(direction.x, -direction.y) * (231f * s);
                DrawSlot(position, s, tool.EquipmentSlotKind(slot), tool.EquipmentSlotSpecies(slot), slot == highlighted,
                    slot == tool.EquipmentSlot, tool.EquipmentSlotLockReason(slot), tool.EquipmentSlotIcon(slot));
            }

            string locked = tool.EquipmentSlotLockReason(highlighted);
            Icon(Area(center, -54f, -118f, 108f, 108f, s), tool.EquipmentSlotIcon(highlighted),
                locked == null ? Color.white : DimIcon);
            // Creature names carry "· Sv n"; use the inner ring's full width so they stay on one line.
            Text(Area(center, -170f, -7f, 340f, 29f, s), tool.EquipmentSlotName(highlighted), 21f * s, TextColor, bold: true);
            string purpose = species?.id switch
            {
                CreatureGrowthDefinition.OctopusId => "Kollarıyla birden çok noktayı kazar",
                CreatureGrowthDefinition.LobsterId => "Kıskaçlarıyla ağır kum kazısı yapar",
                _ => Purpose(preview)
            };
            Text(Area(center, -130f, 25f, 260f, 22f, s), purpose, 15f * s, Muted);
            Text(Area(center, -116f, 52f, 232f, 23f, s), locked ?? Use(input, preview), 15f * s, locked == null ? Teal : Sand,
                bold: true);
            if (locked == null && previewTarget != null)
                Text(Area(center, -109f, 82f, 218f, 26f, s), previewTarget, 13f * s, Sand);

            string controls = input.UsesGamepad ? $"Sağ çubukla yönelt · {WheelBinding(input)} bırak" :
                $"Fareyle yönelt · {input.Hint("Sol tık", "RT")} veya {WheelBinding(input)} bırak";
            Text(Area(center, -230f, 290f, 460f, 24f, s), controls, 15f * s, TextColor);
            DrawAuxiliary(Area(center, -202f, 322f, 192f, 32f, s), s, content, EquipmentKind.Sonar,
                $"El sonarı  {input.Hint("Sağ tık", "LT")}");
            DrawAuxiliary(Area(center, 10f, 322f, 192f, 32f, s), s, content, EquipmentKind.LiftBalloon,
                "Kaldırma balonu · Tekne rafı");
        }

        public void DrawChip(Rect bounds, float s, PlayerInputReader input, Texture2D icon, EquipmentKind kind, string name,
            bool deployed)
        {
            Vector2 origin = bounds.position;
            Icon(Area(origin, 0f, 0f, 48f, 48f, s), icon, deployed ? DimIcon : Color.white);
            Text(new Rect(origin.x + 53f * s, origin.y, bounds.width - 53f * s, 23f * s), name,
                20f * s, TextColor, bold: true, left: true);
            Text(new Rect(origin.x + 53f * s, origin.y + 23f * s, bounds.width - 53f * s, 23f * s),
                deployed ? $"{WheelBinding(input)} Aletler" : $"{Use(input, kind)} · {WheelBinding(input)} Aletler",
                16f * s, Teal, left: true);
        }

        public static string WheelBinding(PlayerInputReader input) => input.Hint("Z", "D-pad ↓");

        public static string Use(PlayerInputReader input, EquipmentKind kind)
        {
            string trigger = input.Hint("Sol tık", "RT");
            return kind switch
            {
                EquipmentKind.Detector => "Otomatik",
                EquipmentKind.Shovel => $"{trigger} Bas / tut",
                EquipmentKind.Scanner => $"{trigger} Tara",
                EquipmentKind.Winch => $"{trigger} Bağla / bırak",
                EquipmentKind.LiftBalloon => input.Hint("E", "A"),
                _ => $"{trigger} Basılı tut"
            };
        }

        private void DrawSlot(Vector2 center, float s, EquipmentKind kind, CreatureGrowthDefinition species,
            bool highlighted, bool equipped, string locked, Texture2D icon)
        {
            float size = (highlighted ? 98f : 86f) * s;
            Color edge = highlighted ? Teal : equipped ? Sand : Border;
            Disc(center, size + 7f * s, new Color(0.012f, 0.035f, 0.055f, 0.92f));
            Disc(center, size, edge);
            Disc(center, size - (highlighted ? 7f : 3f) * s, highlighted ? new Color(0.09f, 0.29f, 0.33f) : Tile);
            float iconSize = highlighted ? 65f : 55f;
            Icon(Area(center, -iconSize * 0.5f, -iconSize * 0.5f - 8f, iconSize, iconSize, s), icon,
                locked != null ? DimIcon : highlighted ? Color.white : new Color(0.87f, 0.91f, 0.93f));
            bool creature = kind is EquipmentKind.Shovel or EquipmentKind.Vacuum;
            Text(Area(center, -50f, 18f, 100f, 18f, s), species is { UsesContactRig: true } ? species.shortName : ShortName(kind),
                (creature ? 11f : 12f) * s,
                locked != null ? Muted : highlighted ? Color.white : TextColor, bold: highlighted);
            if (locked != null)
            {
                Text(Area(center, -52f, 47f, 104f, 17f, s), locked, 12f * s, Sand);
                Vector2 badge = center + new Vector2(29f, -29f) * s;
                Disc(badge, 21f * s, Navy);
                Paint(Area(badge, -4f, -6f, 8f, 7f, s), Texture2D.whiteTexture, Sand);
                Paint(Area(badge, -2f, -4f, 4f, 4f, s), Texture2D.whiteTexture, Navy);
                Paint(Area(badge, -5f, -1f, 10f, 7f, s), Texture2D.whiteTexture, Sand);
            }
        }

        private void DrawAuxiliary(Rect bounds, float s, GameContent content, EquipmentKind kind, string caption)
        {
            Paint(bounds, Texture2D.whiteTexture, Navy);
            Icon(new Rect(bounds.x + 4f * s, bounds.y, 32f * s, 32f * s), content != null ? content.EquipmentIcon(kind) : null,
                Color.white);
            Text(new Rect(bounds.x + 37f * s, bounds.y, bounds.width - 40f * s, bounds.height), caption,
                12f * s, Muted, left: true);
        }

        private static void DrawPointer(Vector2 center, Vector2 tip, float s)
        {
            Matrix4x4 matrix = GUI.matrix;
            Vector2 direction = tip - center;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, center);
            Paint(new Rect(center.x, center.y - s, direction.magnitude, 2f * s), Texture2D.whiteTexture, Teal);
            GUI.matrix = matrix;
            Disc(tip, 9f * s, Teal);
        }

        private void Text(Rect bounds, string text, float size, Color color, bool bold = false, bool left = false)
        {
            label ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset(), clipping = TextClipping.Clip, wordWrap = false };
            label.fontSize = Mathf.Max(1, Mathf.RoundToInt(size));
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            label.normal.textColor = Shadow;
            Rect shadow = bounds;
            shadow.position += new Vector2(1f, Mathf.Max(1f, size * 0.075f));
            GUI.Label(shadow, text, label);
            label.normal.textColor = color;
            GUI.Label(bounds, text, label);
        }

        private static void Paint(Rect bounds, Texture texture, Color tint) =>
            GUI.DrawTexture(bounds, texture, ScaleMode.StretchToFill, true, 0f, tint, 0f, 0f);

        private static void Icon(Rect bounds, Texture2D texture, Color tint)
        {
            if (texture != null)
                Paint(bounds, texture, tint);
        }

        private static Rect Area(Vector2 origin, float x, float y, float width, float height, float s) =>
            new(origin.x + x * s, origin.y + y * s, width * s, height * s);

        private static void Disc(Vector2 center, float diameter, Color color) =>
            Paint(new Rect(center - Vector2.one * (diameter * 0.5f), Vector2.one * diameter), Circle, color);

        private static Texture2D Circle
        {
            get
            {
                if (circle != null)
                    return circle;
                const int size = 256;
                circle = new Texture2D(size, size, TextureFormat.RGBA32, false)
                    { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[size * size];
                Vector2 center = Vector2.one * ((size - 1) * 0.5f);
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), center);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(size * 0.5f - distance)));
                }
                circle.SetPixels32(pixels);
                circle.Apply(false, true);
                return circle;
            }
        }

        public static string ShortName(EquipmentKind kind) => kind switch
        {
            EquipmentKind.Shovel => "Kazıcı Yengeç",
            EquipmentKind.Vacuum => "Emici Salyangoz",
            EquipmentKind.Jet => "Su jeti",
            EquipmentKind.Drill => "Matkap",
            EquipmentKind.Detector => "Dedektör",
            EquipmentKind.Scanner => "Tarayıcı",
            EquipmentKind.Magnet => "Mıknatıs",
            EquipmentKind.Cutter => "Kesici",
            _ => "Çekici"
        };

        private static string Purpose(EquipmentKind kind) => kind switch
        {
            EquipmentKind.Shovel => "Dar ve derin kum kazısı",
            EquipmentKind.Vacuum => "Geniş alanda kumu emer",
            EquipmentKind.Jet => "İnce tortuyu yüzeyden yıkar",
            EquipmentKind.Drill => "Kaya ve sert zemini kırar",
            EquipmentKind.Detector => "Gömülü metale yaklaştıkça öter",
            EquipmentKind.Scanner => "Yükün boyutunu ve derinliğini ölçer",
            EquipmentKind.Magnet => "Açıkta kalan küçük metalleri çeker",
            EquipmentKind.Cutter => "Metal panelleri keserek açar",
            _ => "Ağır yükü halatla sürükler"
        };
    }
}
