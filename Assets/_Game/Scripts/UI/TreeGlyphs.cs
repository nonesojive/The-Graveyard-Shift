using GraveyardShift.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Shapes the upgrade tree draws in code (tree revamp, 2026-11-23): the small corner badges (what kind of upgrade a
    /// node is) and the few icons with no model (moon, wind, boot, sack; mana and hand since 2026-12-04), in white on a
    /// unit box scaled to the element.
    /// </summary>
    public sealed class TreeGlyph : VisualElement
    {
        string _glyph;
        NodeBadge _badge;
        Color _colour = Color.white;

        /// <summary>A glyph icon ("glyph:moon") or, with <paramref name="badge"/>, a badge.</summary>
        public TreeGlyph(string glyph, NodeBadge badge = NodeBadge.None)
        {
            _glyph = glyph; _badge = badge;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void SetColour(Color c)
        {
            if (c == _colour) return;
            _colour = c;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            float s = Mathf.Min(r.width, r.height);
            if (s <= 0) return;
            var p = ctx.painter2D;
            var o = new Vector2(r.x + (r.width - s) * 0.5f, r.y + (r.height - s) * 0.5f);
            Vector2 P(float x, float y) => o + new Vector2(x * s, y * s);
            p.strokeColor = _colour;
            p.fillColor = _colour;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            p.lineWidth = Mathf.Max(1.5f, s * 0.11f);
            if (_badge != NodeBadge.None) { DrawBadge(p, P, s); return; }
            switch (_glyph)
            {
                case "glyph:moon":
                    // A crescent: a full disc with a second, offset arc cut back in.
                    p.BeginPath();
                    p.Arc(P(0.5f, 0.5f), s * 0.4f, 40f, 320f);
                    p.Arc(P(0.64f, 0.42f), s * 0.3f, 300f, 60f, ArcDirection.CounterClockwise);
                    p.ClosePath();
                    p.Fill();
                    break;
                case "glyph:wind":
                    p.lineWidth = s * 0.09f;
                    Curl(p, P, 0.32f, 0.12f, 0.78f, 0.12f);
                    Curl(p, P, 0.5f, 0.1f, 0.86f, 0.16f);
                    Curl(p, P, 0.68f, 0.18f, 0.7f, 0.1f);
                    break;
                case "glyph:boot":
                    p.BeginPath();
                    p.MoveTo(P(0.3f, 0.12f)); p.LineTo(P(0.56f, 0.12f)); p.LineTo(P(0.56f, 0.6f));
                    p.LineTo(P(0.84f, 0.7f)); p.LineTo(P(0.86f, 0.86f)); p.LineTo(P(0.24f, 0.86f));
                    p.LineTo(P(0.27f, 0.5f)); p.ClosePath();
                    p.Fill();
                    break;
                case "glyph:mana":
                    // A drop (the powers web, 2026-12-04): a point at the top, a round belly below.
                    p.BeginPath();
                    p.MoveTo(P(0.5f, 0.1f));
                    p.BezierCurveTo(P(0.62f, 0.34f), P(0.82f, 0.48f), P(0.82f, 0.64f));
                    p.BezierCurveTo(P(0.82f, 0.84f), P(0.66f, 0.92f), P(0.5f, 0.92f));
                    p.BezierCurveTo(P(0.34f, 0.92f), P(0.18f, 0.84f), P(0.18f, 0.64f));
                    p.BezierCurveTo(P(0.18f, 0.48f), P(0.38f, 0.34f), P(0.5f, 0.1f));
                    p.ClosePath();
                    p.Fill();
                    break;
                case "glyph:hand":
                    // The Grasp: an open palm, four fingers up and the thumb out to the side.
                    p.BeginPath();
                    p.MoveTo(P(0.28f, 0.5f)); p.LineTo(P(0.72f, 0.5f)); p.LineTo(P(0.7f, 0.78f));
                    p.LineTo(P(0.58f, 0.9f)); p.LineTo(P(0.38f, 0.9f)); p.LineTo(P(0.28f, 0.76f)); p.ClosePath();
                    p.Fill();
                    p.lineWidth = s * 0.1f;
                    for (int i = 0; i < 4; i++)
                    {
                        float x = 0.33f + i * 0.115f, top = i == 1 || i == 2 ? 0.12f : 0.2f;
                        p.BeginPath(); p.MoveTo(P(x, 0.52f)); p.LineTo(P(x, top)); p.Stroke();
                    }
                    p.BeginPath(); p.MoveTo(P(0.3f, 0.66f)); p.LineTo(P(0.14f, 0.46f)); p.Stroke();
                    break;
                case "glyph:sack":
                    p.BeginPath();
                    p.MoveTo(P(0.4f, 0.28f)); p.LineTo(P(0.6f, 0.28f));
                    p.BezierCurveTo(P(0.95f, 0.45f), P(0.95f, 0.9f), P(0.5f, 0.9f));
                    p.BezierCurveTo(P(0.05f, 0.9f), P(0.05f, 0.45f), P(0.4f, 0.28f));
                    p.ClosePath();
                    p.Fill();
                    p.BeginPath(); // the tied neck
                    p.MoveTo(P(0.36f, 0.14f)); p.LineTo(P(0.5f, 0.26f)); p.LineTo(P(0.64f, 0.14f));
                    p.Stroke();
                    break;
            }
        }

        static void Curl(Painter2D p, System.Func<float, float, Vector2> P, float y, float x0, float x1, float curl)
        {
            p.BeginPath();
            p.MoveTo(P(x0, y));
            p.LineTo(P(x1 - curl, y));
            p.ArcTo(P(x1 + 0.02f, y), P(x1 + 0.02f, y - curl), curl);
            p.Stroke();
        }

        void DrawBadge(Painter2D p, System.Func<float, float, Vector2> P, float s)
        {
            switch (_badge)
            {
                case NodeBadge.Speed: // two chevrons
                    for (int i = 0; i < 2; i++)
                    {
                        float x = 0.28f + i * 0.28f;
                        p.BeginPath(); p.MoveTo(P(x, 0.25f)); p.LineTo(P(x + 0.2f, 0.5f)); p.LineTo(P(x, 0.75f)); p.Stroke();
                    }
                    break;
                case NodeBadge.Swing: // a spark
                    p.BeginPath();
                    p.MoveTo(P(0.58f, 0.12f)); p.LineTo(P(0.3f, 0.55f)); p.LineTo(P(0.5f, 0.55f));
                    p.LineTo(P(0.42f, 0.88f)); p.LineTo(P(0.72f, 0.42f)); p.LineTo(P(0.52f, 0.42f)); p.ClosePath();
                    p.Fill();
                    break;
                case NodeBadge.Plus:
                    p.BeginPath(); p.MoveTo(P(0.5f, 0.22f)); p.LineTo(P(0.5f, 0.78f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.22f, 0.5f)); p.LineTo(P(0.78f, 0.5f)); p.Stroke();
                    break;
                case NodeBadge.Percent:
                    p.lineWidth = s * 0.09f;
                    p.BeginPath(); p.MoveTo(P(0.72f, 0.24f)); p.LineTo(P(0.28f, 0.76f)); p.Stroke();
                    p.BeginPath(); p.Arc(P(0.32f, 0.3f), s * 0.09f, 0f, 360f); p.Stroke();
                    p.BeginPath(); p.Arc(P(0.68f, 0.7f), s * 0.09f, 0f, 360f); p.Stroke();
                    break;
                case NodeBadge.Reach: // a double-headed arrow: further
                    p.BeginPath(); p.MoveTo(P(0.18f, 0.5f)); p.LineTo(P(0.82f, 0.5f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.34f, 0.32f)); p.LineTo(P(0.16f, 0.5f)); p.LineTo(P(0.34f, 0.68f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.66f, 0.32f)); p.LineTo(P(0.84f, 0.5f)); p.LineTo(P(0.66f, 0.68f)); p.Stroke();
                    break;
                case NodeBadge.Time: // a clock
                    p.lineWidth = s * 0.09f;
                    p.BeginPath(); p.Arc(P(0.5f, 0.5f), s * 0.3f, 0f, 360f); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.5f, 0.32f)); p.LineTo(P(0.5f, 0.5f)); p.LineTo(P(0.64f, 0.58f)); p.Stroke();
                    break;
                case (NodeBadge)99: // the padlock (locked nodes)
                    p.lineWidth = s * 0.09f;
                    p.BeginPath(); p.Arc(P(0.5f, 0.42f), s * 0.16f, 180f, 360f); p.Stroke();
                    p.BeginPath();
                    p.MoveTo(P(0.28f, 0.44f)); p.LineTo(P(0.72f, 0.44f)); p.LineTo(P(0.72f, 0.8f)); p.LineTo(P(0.28f, 0.8f)); p.ClosePath();
                    p.Fill();
                    break;
            }
        }

        /// <summary>The padlock shown on a locked node's badge spot.</summary>
        public const NodeBadge Padlock = (NodeBadge)99;

        public void SetBadge(NodeBadge b)
        {
            if (b == _badge) return;
            _badge = b;
            MarkDirtyRepaint();
        }
    }
}
