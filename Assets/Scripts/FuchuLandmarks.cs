using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// Both maps use local metres east/north of the Cesium origin.
internal sealed class FuchuLandmarks
{
    private sealed class Place
    {
        public Vector2 Point;
        public int Priority;
        public GUIContent Full, Short;
    }
    private readonly List<Place> places = new List<Place>();
    private readonly List<Rect> occupied = new List<Rect>();
    private GUIStyle style;
    private static readonly Color Pin = new Color32(255, 219, 125, 255);
    private static readonly Color Panel = new Color32(7, 19, 26, 228);

    internal FuchuLandmarks(Vector3 center)
    {
        var data = Resources.Load<TextAsset>("FuchuLandmarks");
        if (data == null) { Debug.LogWarning("施設名マスターが見つかりません"); return; }
        var rows = data.text.Split('\n');
        var origin = new Vector2(center.x, center.z);
        for (int i = 1; i < rows.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(rows[i])) continue;
            var fields = ParseRow(rows[i]);
            if (fields.Count < 7 || fields[0].Length == 0 ||
                !int.TryParse(fields[4], out int priority) ||
                !float.TryParse(fields[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(fields[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) ||
                !float.IsFinite(x) || !float.IsFinite(z))
            {
                Debug.LogWarning($"施設名マスターの{i+1}行目を読み込めません");
                continue;
            }
            var point = new Vector2(x, z);
            if ((point-origin).sqrMagnitude > 1000f*1000f) continue;
            places.Add(new Place {
                Point = point, Priority = priority,
                Full = fields[2] == "1" ? new GUIContent(fields[0]) : null,
                Short = fields[3] == "1" ? new GUIContent(fields[1].Length == 0 ? fields[0] : fields[1]) : null
            });
        }
        places.Sort((a,b) => a.Priority.CompareTo(b.Priority));
    }

    // Spreadsheet exports can quote commas and escape quotes by doubling them.
    private static List<string> ParseRow(string line)
    {
        var fields = new List<string>();
        var text = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (quoted && i+1 < line.Length && line[i+1] == '"') { text.Append(c); i++; }
                else quoted = !quoted;
            }
            else if (c == ',' && !quoted) { fields.Add(text.ToString().Trim()); text.Clear(); }
            else text.Append(c);
        }
        if (quoted) fields.Clear();
        fields.Add(text.ToString().Trim());
        return fields;
    }

    internal void Begin() => occupied.Clear();
    internal void Reserve(Vector2 point, float size) =>
        occupied.Add(new Rect(point.x-size/2, point.y-size/2, size, size));

    internal void Draw(Rect frame, Vector2 center, float radius, bool mini)
    {
        style ??= new GUIStyle(GUI.skin.label) {
            alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), richText = false,
            normal = { textColor = Color.white }
        };
        style.fontSize = mini ? 11 : Mathf.Clamp(Mathf.RoundToInt(frame.width/65), 11, 16);
        Color previous = GUI.color;
        foreach (var place in places)
        {
            var label = mini ? place.Short : place.Full;
            if (label == null) continue;
            var delta = place.Point - center;
            if (delta.sqrMagnitude > radius*radius) continue;
            Vector2 pin = frame.center + new Vector2(delta.x,-delta.y)*(frame.width/(2*radius));
            float width = Mathf.Min(frame.width, Mathf.Ceil(style.CalcSize(label).x)+10);
            float height = style.fontSize + 6;
            if (!Layout(frame, pin, width, height, out Rect box)) continue;
            Vector2 end = new Vector2(Mathf.Clamp(pin.x,box.x,box.xMax), Mathf.Clamp(pin.y,box.y,box.yMax));
            var line = end-pin;
            GUI.color = Pin;
            if (line.sqrMagnitude > 1)
            {
                Matrix4x4 old = GUI.matrix;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(line.y,line.x)*Mathf.Rad2Deg,pin);
                GUI.DrawTexture(new Rect(pin.x,pin.y,line.magnitude,1),Texture2D.whiteTexture);
                GUI.matrix = old;
            }
            GUI.DrawTexture(new Rect(pin.x-2,pin.y-2,5,5),Texture2D.whiteTexture);
            GUI.color = Panel;
            GUI.DrawTexture(box,Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(box,label,style);
        }
        GUI.color = previous;
    }

    private bool Layout(Rect frame, Vector2 pin, float w, float h, out Rect box)
    {
        for (int step=0; step<4; step++)
        for (int side=0; side<2; side++)
        {
            float y = pin.y + (side==0 ? -h-6-step*(h+2) : 6+step*(h+2));
            if (y<frame.y || y+h>frame.yMax) continue;
            box = new Rect(Mathf.Clamp(pin.x-w/2,frame.x,frame.xMax-w), y, w,h);
            bool free = true;
            foreach (Rect other in occupied)
                if (box.Overlaps(other)) { free=false; break; }
            if (!free) continue;
            occupied.Add(new Rect(box.x-2,box.y-2,w+4,h+4));
            return true;
        }
        box = default;
        return false;
    }
}
