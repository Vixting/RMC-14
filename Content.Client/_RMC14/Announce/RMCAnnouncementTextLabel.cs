using System.Numerics;
using System.Text;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.Announce;

public sealed class RMCAnnouncementTextLabel : Control
{
    public static readonly Color DefaultShadowColor = Color.Black.WithAlpha(0.85f);
    private const float OutlineFontSizeRatio = 10;

    private readonly List<Color> _colors = new();
    private readonly List<(int Start, int Length)> _lines = new();
    private Font? _font;
    private int _fontSize;
    private string _text = string.Empty;
    private float _shadowOffset = 1;
    private bool _outlined;
    private Color _textModulate = Color.White;
    private Color _shadowModulate = Color.White;

    public Color ShadowColor = DefaultShadowColor;

    public RMCAnnouncementTextLabel()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    public float ShadowOffset
    {
        get => _shadowOffset;
        set
        {
            _shadowOffset = value;
            InvalidateMeasure();
        }
    }

    public bool Outlined
    {
        get => _outlined;
        set
        {
            _outlined = value;
            InvalidateMeasure();
        }
    }

    private float Outline => GetOutlineThickness(_shadowOffset, _fontSize);

    public static float GetOutlineThickness(float shadowOffset, int fontSize)
    {
        return MathF.Max(shadowOffset, MathF.Round(fontSize / OutlineFontSizeRatio, MidpointRounding.AwayFromZero));
    }

    public static float GetReservedWidth(bool outlined, float shadowOffset, int fontSize)
    {
        return outlined ? GetOutlineThickness(shadowOffset, fontSize) * 2 : shadowOffset;
    }

    public void SetModulate(Color text, Color shadow)
    {
        _textModulate = text;
        _shadowModulate = shadow;
    }

    public void SetFont(IPrototypeManager prototype, IResourceCache resourceCache, string fontId, int size)
    {
        _font = RMCAnnouncementText.GetFont(prototype, resourceCache, fontId, size);
        _fontSize = size;
        InvalidateMeasure();
    }

    public void SetText(string text, Color color)
    {
        SetSegments(new[] { (text, color) });
    }

    public void SetSegments(IReadOnlyList<(string Text, Color Color)> segments)
    {
        var builder = new StringBuilder();
        _colors.Clear();
        foreach (var (text, color) in segments)
        {
            builder.Append(text);
            for (var i = 0; i < text.Length; i++)
            {
                _colors.Add(color);
            }
        }

        var combined = builder.ToString();
        if (combined == _text)
            return;

        _text = combined;
        InvalidateMeasure();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _lines.Clear();
        if (_font == null || _text.Length == 0)
            return Vector2.Zero;

        var outline = GetReservedWidth(_outlined, _shadowOffset, _fontSize);
        var maxWidth = MathF.Max(0, availableSize.X - outline);
        _lines.AddRange(RMCAnnouncementText.WrapLines(_text, _font, _fontSize, maxWidth));

        var width = 0f;
        foreach (var (start, length) in _lines)
        {
            width = MathF.Max(width, GetLineWidth(_font, start, length, 1));
        }

        return new Vector2(width + outline, _lines.Count * _font.GetLineHeight(1) + outline);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_font == null || _lines.Count == 0)
            return;

        var scale = UIScale;
        var origin = _outlined ? new Vector2(MathF.Round(Outline * scale)) : Vector2.Zero;
        var ascent = _font.GetAscent(scale);
        var lineHeight = _font.GetLineHeight(scale);

        for (var line = 0; line < _lines.Count; line++)
        {
            var (start, length) = _lines[line];
            var baseline = origin + new Vector2(0, ascent + line * lineHeight);
            DrawLine(handle, _font, start, length, baseline, scale, true);
            DrawLine(handle, _font, start, length, baseline, scale, false);
        }
    }

    private void DrawLine(DrawingHandleScreen handle, Font font, int start, int length, Vector2 baseline, float scale, bool outline)
    {
        var end = start + length;
        var i = start;
        while (i < end)
        {
            if (!Rune.TryGetRuneAt(_text, i, out var rune))
            {
                i++;
                continue;
            }

            var color = _colors[i];
            if (color.A > 0)
            {
                if (outline)
                {
                    var shadow = ShadowColor.WithAlpha(ShadowColor.A * color.A) * _shadowModulate;
                    if (_outlined)
                        font.DrawCharOutline(handle, rune, baseline, scale, new TextOutline(Outline, shadow));
                    else
                        font.DrawChar(handle, rune, baseline + new Vector2(MathF.Round(_shadowOffset * scale)), scale, shadow);
                }
                else
                {
                    font.DrawChar(handle, rune, baseline, scale, color * _textModulate);
                }
            }

            baseline.X += font.GetCharMetrics(rune, scale)?.Advance ?? 0;
            i += rune.Utf16SequenceLength;
        }
    }

    private float GetLineWidth(Font font, int start, int length, float scale)
    {
        var width = 0f;
        var end = start + length;
        var i = start;
        while (i < end)
        {
            if (!Rune.TryGetRuneAt(_text, i, out var rune))
            {
                i++;
                continue;
            }

            width += font.GetCharMetrics(rune, scale)?.Advance ?? 0;
            i += rune.Utf16SequenceLength;
        }

        return width;
    }
}
