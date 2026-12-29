using FontStashSharp;
using FontStashSharp.Interfaces;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace UIEngine.Rendering;

/// <summary>SpriteBatch's deferred drawing through the sprite effect: quads in call order, each carrying its draw's style (SpriteEffectVertex).</summary>
/// <remarks>
/// <para>
/// Draws exactly where SpriteBatch would -- the same corners (SpriteEffectQuads), the same premultiplied colour, AlphaBlend, no
/// depth -- so a renderer moved onto it looks the same until it asks for a style. Quads are kept until End, then
/// drawn in the order they were given, one draw call per run of quads sharing a texture, as SpriteBatch's Deferred mode does.
/// </para>
/// <para>
/// Everything queued together is drawn under one glow and one tile overlay. Setting either draws nothing: only a quad that reads
/// it, while quads queued before it read another, has those drawn first. So the map's light, set for its own draws and cleared
/// after them, never splits it from the interface around it.
/// </para>
/// <para>
/// Strings reach it through FontStashSharp's IFontStashRenderer, one sprite per glyph -- the route FontStashSharp's own
/// SpriteBatch drawing takes, measured faster than its quad-level IFontStashRenderer2 -- so text stays in the same order as
/// everything around it. Positions are moved by DrawOffset as they are queued and mapped by an orthographic projection of the
/// viewport at End -- SpriteBatch's own mapping, with a translation for its transform.
/// </para>
/// <para>
/// Scrolling and clipping never end a run: DrawOffset and ClipRectangle are taken by each quad as it is queued (the clip in
/// its vertices, for the effect to discard by), so a scrolled list nested in a window draws in the same run as the window.
/// </para>
/// <para>
/// Outlined text is two draws per glyph, not ContrastTextRenderer's nine, in the nine's order: the whole string's outline
/// layer (SpriteDrawStyle.OutlineOnly), then its fill, so no glyph's outline covers a neighbour's fill. An outline layer's
/// source and quad grow by a texel on every side -- FontStashSharp's atlas leaves a clear gap of more than that between
/// glyphs, so nothing of a neighbour is read -- and the sprite effect draws into it what the eight black copies would.
/// </para>
/// <para>
/// A Silhouette draw shows only where the SilhouetteMask draws before it are painted, through the stencil buffer: the host
/// asks for DepthStencilFormat, and without a stencil a silhouette shows whole.
/// </para>
/// </remarks>
public sealed class SpriteEffectBatch : ISpriteDrawTarget, IFontStashRenderer
{
    /// <summary>The back buffer format a host asks for, whose stencil holds the silhouette mask.</summary>
    public const DepthFormat DepthStencilFormat = DepthFormat.Depth24Stencil8;

    private static readonly DepthStencilState WriteSilhouetteMask = new()
    {
        DepthBufferEnable = false,
        DepthBufferWriteEnable = false,
        StencilEnable = true,
        StencilFunction = CompareFunction.Always,
        StencilPass = StencilOperation.Replace,
        ReferenceStencil = 1,
    };

    private static readonly DepthStencilState InsideSilhouetteMask = new()
    {
        DepthBufferEnable = false,
        DepthBufferWriteEnable = false,
        StencilEnable = true,
        StencilFunction = CompareFunction.Equal,
        ReferenceStencil = 1,
    };

    private static readonly BlendState NoColor = new() { ColorWriteChannels = ColorWriteChannels.None };

    private const int QuadsPerDrawBuffer = 2048;
    private const int DiamondTextureWidth = 256;
    private const int DiamondTextureHeight = DiamondTextureWidth / 2;
    private const int DiscTextureSide = 128;

    private readonly EffectParameter _matrixTransform;
    private readonly EffectParameter _glowTexture;
    private readonly EffectParameter _glowTransformX;
    private readonly EffectParameter _glowTransformY;
    private readonly EffectParameter _glowTexelSize;
    private readonly EffectParameter _lightTexture;
    private readonly EffectParameter _churnTexture;
    private readonly EffectParameter _churnFirstTile;
    private readonly EffectParameter _churnPhase;
    private readonly EffectParameter _areaTexture;
    private readonly EffectParameter _areaSolidColor;
    private readonly EffectParameter _areaDashedColor;
    private readonly EffectParameter _areaThinColor;
    private readonly EffectParameter _areaRingPhase;
    private readonly EffectParameter _areaHatching;
    private readonly EffectParameter _tileOverlayTexture;
    private readonly EffectParameter _tileOverlayTransformX;
    private readonly EffectParameter _tileOverlayTransformY;
    private readonly EffectParameter _tileOverlayTilePixels;
    private readonly EffectParameter _tileOverlayRise;
    private readonly EffectParameter _tileOverlayTexelSize;
    private readonly EffectPass _pass;

    /// <summary>One transparent texel: what lit draws read when the batch has no glow, so they come out unlit, and what a tile overlay draw reads with no overlay.</summary>
    private readonly Texture2D _noGlowTexture;

    /// <summary>One white texel: what FillRectangle draws, tinted by its colour, and what LitByLight draws read when the batch has no light, so they come out unchanged.</summary>
    private readonly Texture2D _whiteTexture;
    private readonly Texture2D _diamondTexture;
    private readonly Texture2D _discTexture;
    private readonly DynamicVertexBuffer _vertexBuffer;
    private readonly IndexBuffer _indexBuffer;

    private SpriteEffectVertex[] _vertices = new SpriteEffectVertex[QuadsPerDrawBuffer * SpriteEffectQuads.VerticesPerQuad];
    private Texture2D[] _textures = new Texture2D[QuadsPerDrawBuffer];
    private int _quadCount;

    /// <summary>Whether any queued quad is a SilhouetteMask or Silhouette draw, so a flush without one never looks at its quads' modes.</summary>
    private bool _isSilhouetteQueued;

    /// <summary>Whether the last run drawn wrote the silhouette mask, so the next one that does adds to it.</summary>
    private bool _isWritingSilhouetteMask;

    private bool _isDrawing;
    private SpriteEffectGlow _glow;
    private SpriteEffectTileOverlay _tileOverlay;

    /// <summary>The DrawOffset in force when Glow or TileOverlay was set (or the offset last changed while one was): their transforms were given in draw space before it.</summary>
    private Vector2 _placementDrawOffset;

    /// <summary>Goes up whenever Glow, TileOverlay or where they are placed changes, so whether a quad reads what the queued ones do is one comparison.</summary>
    private int _placementVersion;

    /// <summary>The glow the queued quads that read one are drawn under, the offset it was placed at, and the _placementVersion it was taken at; NothingRead while none reads one.</summary>
    private SpriteEffectGlow _queuedGlow;
    private Vector2 _queuedGlowDrawOffset;
    private int _queuedGlowVersion = NothingRead;

    /// <summary>The same for the tile overlay.</summary>
    private SpriteEffectTileOverlay _queuedTileOverlay;
    private Vector2 _queuedTileOverlayDrawOffset;
    private int _queuedTileOverlayVersion = NothingRead;

    private const int NothingRead = -1;

    private Vector2 _drawOffset;
    private Rectangle? _clipRectangle;
    private SpriteEffectClipRectangle _vertexClip = SpriteEffectClipRectangle.None;

    /// <summary>The style IFontStashRenderer.Draw gives the glyphs of the string DrawString or DrawOutlinedString is drawing.</summary>
    private SpriteDrawStyle _textStyle;

    /// <summary>How far those glyphs lean, and the screen y their slant leaves in place.</summary>
    private float _textSlant;
    private float _textSlantBaselineY;

    public SpriteEffectBatch(GraphicsDevice graphicsDevice, Effect spriteEffect)
    {
        GraphicsDevice = graphicsDevice;
        _matrixTransform = spriteEffect.Parameters["MatrixTransform"];
        _glowTexture = spriteEffect.Parameters["GlowTexture"];
        _glowTransformX = spriteEffect.Parameters["GlowTransformX"];
        _glowTransformY = spriteEffect.Parameters["GlowTransformY"];
        _glowTexelSize = spriteEffect.Parameters["GlowTexelSize"];
        _lightTexture = spriteEffect.Parameters["LightTexture"];
        _churnTexture = spriteEffect.Parameters["ChurnTexture"];
        _churnFirstTile = spriteEffect.Parameters["ChurnFirstTile"];
        _churnPhase = spriteEffect.Parameters["ChurnPhase"];
        _areaTexture = spriteEffect.Parameters["AreaTexture"];
        _areaSolidColor = spriteEffect.Parameters["AreaSolidColor"];
        _areaDashedColor = spriteEffect.Parameters["AreaDashedColor"];
        _areaThinColor = spriteEffect.Parameters["AreaThinColor"];
        _areaRingPhase = spriteEffect.Parameters["AreaRingPhase"];
        _areaHatching = spriteEffect.Parameters["AreaHatching"];
        _tileOverlayTexture = spriteEffect.Parameters["TileOverlayTexture"];
        _tileOverlayTransformX = spriteEffect.Parameters["TileOverlayTransformX"];
        _tileOverlayTransformY = spriteEffect.Parameters["TileOverlayTransformY"];
        _tileOverlayTilePixels = spriteEffect.Parameters["TileOverlayTilePixels"];
        _tileOverlayRise = spriteEffect.Parameters["TileOverlayRise"];
        _tileOverlayTexelSize = spriteEffect.Parameters["TileOverlayTexelSize"];
        _pass = spriteEffect.CurrentTechnique.Passes[0];
        _noGlowTexture = new Texture2D(graphicsDevice, 1, 1);
        _noGlowTexture.SetData([Color.Transparent]);
        _whiteTexture = new Texture2D(graphicsDevice, 1, 1);
        _whiteTexture.SetData([Color.White]);
        _diamondTexture = DiamondTexture(graphicsDevice);
        _discTexture = DiscTexture(graphicsDevice);
        _vertexBuffer = new DynamicVertexBuffer(graphicsDevice, SpriteEffectVertex.Declaration, QuadsPerDrawBuffer * SpriteEffectQuads.VerticesPerQuad, BufferUsage.WriteOnly);
        _indexBuffer = new IndexBuffer(graphicsDevice, IndexElementSize.SixteenBits, QuadsPerDrawBuffer * SpriteEffectQuads.IndicesPerQuad, BufferUsage.WriteOnly);
        _indexBuffer.SetData(SpriteEffectQuads.Indices(QuadsPerDrawBuffer));
    }

    public GraphicsDevice GraphicsDevice { get; }

    /// <summary>The light the lit draws read; None (unlit) from each Begin until set.</summary>
    /// <remarks>Each quad is drawn under the glow it was queued with, so a pass can light one part (the map) and leave the rest unlit. Its transform is in draw space as the caller sees it, before DrawOffset.</remarks>
    public SpriteEffectGlow Glow
    {
        get => _glow;
        set
        {
            if (value == _glow)
            {
                return;
            }

            _glow = value;
            _placementDrawOffset = _drawOffset;
            _placementVersion++;
        }
    }

    /// <summary>What TileOverlay draws read; None from each Begin until set.</summary>
    /// <remarks>Each TileOverlay draw reads the one it was queued with, as with Glow. Its transform is in draw space as the caller sees it, before DrawOffset.</remarks>
    public SpriteEffectTileOverlay TileOverlay
    {
        get => _tileOverlay;
        set
        {
            if (value == _tileOverlay)
            {
                return;
            }

            _tileOverlay = value;
            _placementDrawOffset = _drawOffset;
            _placementVersion++;
        }
    }

    /// <summary>Added to every position drawn from now on: how a scrolled element's content, drawn in its own coordinates, lands on screen. Zero from each Begin.</summary>
    /// <remarks>Changing it draws nothing. A glow or tile overlay set now moves with it: what reads either after the change reads it placed at the new offset.</remarks>
    public Vector2 DrawOffset
    {
        get => _drawOffset;
        set
        {
            if (value == _drawOffset)
            {
                return;
            }

            if (_glow.IsPlaced || _tileOverlay.Texture is not null)
            {
                _placementDrawOffset = value;
                _placementVersion++;
            }

            _drawOffset = value;
        }
    }

    /// <summary>Where everything drawn from now on may show, in screen pixels (draw space after DrawOffset); null for anywhere. Null from each Begin.</summary>
    /// <remarks>Each quad carries it and the effect discards what falls outside, so changing it never ends a run; a quad wholly outside is not queued at all.</remarks>
    public Rectangle? ClipRectangle
    {
        get => _clipRectangle;
        set
        {
            _clipRectangle = value;
            _vertexClip = value is { } rectangle ? SpriteEffectClipRectangle.From(rectangle) : SpriteEffectClipRectangle.None;
        }
    }

    /// <summary>Opens a pass: point sampling, no offset, no clip, unlit, no tile overlay.</summary>
    /// <exception cref="InvalidOperationException">A Begin is already open.</exception>
    public void Begin()
    {
        if (_isDrawing)
        {
            throw new InvalidOperationException("SpriteEffectBatch.Begin was called again before End.");
        }

        _isDrawing = true;
        _isWritingSilhouetteMask = false;
        _glow = SpriteEffectGlow.None;
        _tileOverlay = SpriteEffectTileOverlay.None;
        _placementDrawOffset = Vector2.Zero;
        _placementVersion = 0;
        _queuedGlowVersion = NothingRead;
        _queuedTileOverlayVersion = NothingRead;
        _drawOffset = Vector2.Zero;
        ClipRectangle = null;
    }

    /// <summary>Draws every quad since Begin, in order.</summary>
    /// <exception cref="InvalidOperationException">No Begin is open.</exception>
    public void End()
    {
        if (!_isDrawing)
        {
            throw new InvalidOperationException("SpriteEffectBatch.End was called without Begin.");
        }

        _isDrawing = false;
        Flush();
    }

    public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style) =>
        AddQuad(texture, new Vector2(destination.X, destination.Y), new Vector2(destination.Width, destination.Height), 0f, Vector2.Zero, SpriteEffectQuads.NormalizedSource(source, new Point(texture.Width, texture.Height)), color, SpriteEffects.None, style);

    public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style)
    {
        var sourceSize = source is { } rectangle ? new Vector2(rectangle.Width, rectangle.Height) : new Vector2(texture.Width, texture.Height);
        var normalizedOrigin = new Vector2(sourceSize.X == 0f ? 0f : origin.X / sourceSize.X, sourceSize.Y == 0f ? 0f : origin.Y / sourceSize.Y);
        AddQuad(texture, position, sourceSize * scale, rotation, normalizedOrigin, SpriteEffectQuads.NormalizedSource(source, new Point(texture.Width, texture.Height)), color, effects, style);
    }

    public void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style) =>
        AddQuad(_whiteTexture, new Vector2(destination.X, destination.Y), new Vector2(destination.Width, destination.Height), 0f, Vector2.Zero, SpriteEffectQuads.NormalizedSource(null, new Point(1, 1)), color, SpriteEffects.None, style);

    public void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style) =>
        AddQuad(_whiteTexture, position, size, rotation, normalizedOrigin, SpriteEffectQuads.NormalizedSource(null, new Point(1, 1)), color, SpriteEffects.None, style);

    public void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style) =>
        AddQuad(_diamondTexture, topLeft, size, 0f, Vector2.Zero, SpriteEffectQuads.NormalizedSource(null, new Point(DiamondTextureWidth, DiamondTextureHeight)), color, SpriteEffects.None, style);

    public void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style) =>
        AddQuad(_discTexture, centre - new Vector2(radius), new Vector2(radius * 2f), 0f, Vector2.Zero, SpriteEffectQuads.NormalizedSource(null, new Point(DiscTextureSide, DiscTextureSide)), color, SpriteEffects.None, style);

    public Vector2 SnapToWholePixel(Vector2 position) => SpriteEffectQuads.OnWholeScreenPixel(position, _drawOffset);

    /// <summary>Draws text starting on a whole screen pixel -- see OnWholeScreenPixel; its glyphs keep their own places within the string.</summary>
    /// <remarks>Rounded once for the string, after DrawOffset: the atlas is point sampled, so text at a fractional screen position -- inside a window placed on a half pixel -- loses a row of its ink, while rounding each glyph apart would scatter them by a pixel.</remarks>
    public bool CouldShowBetween(float top, float bottom) =>
        _clipRectangle is not { } clip || (bottom + _drawOffset.Y > clip.Top && top + _drawOffset.Y < clip.Bottom);

    public void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis)
    {
        position = SnapToWholePixel(position);
        _textStyle = style;
        _textSlant = glyphSynthesis.Slant;
        _textSlantBaselineY = position.Y + _drawOffset.Y + glyphSynthesis.BaselineY;
        font.DrawText(this, text, position, color, characterSpacing: glyphSynthesis.CharacterSpacing);
        _textStyle = default;
        _textSlant = 0f;
    }

    public void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style)
    {
        position = SnapToWholePixel(position);
        _textStyle = style with { OutlineOnly = true };
        font.DrawText(this, text, position, ContrastTextRenderer.OutlineColor * alphaMultiplier);
        _textStyle = style;
        font.DrawText(this, text, position, fillColor * alphaMultiplier);
        _textStyle = default;
    }

    /// <summary>One glyph; an outline layer's source and quad grown by a texel on every side, its origin moved with them so the glyph itself stays put.</summary>
    void IFontStashRenderer.Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 scale, float depth)
    {
        if (_textStyle.OutlineOnly && source is { } glyph)
        {
            Draw(texture, position, new Rectangle(glyph.X - 1, glyph.Y - 1, glyph.Width + 2, glyph.Height + 2), color, rotation, Vector2.One, scale, SpriteEffects.None, _textStyle);
            return;
        }

        Draw(texture, position, source, color, rotation, Vector2.Zero, scale, SpriteEffects.None, _textStyle);
    }

    private void AddQuad(Texture2D texture, Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Vector4 normalizedSource, Color color, SpriteEffects effects, SpriteDrawStyle style)
    {
        if (style.Glow is SpriteGlow.AtGroundPoint or SpriteGlow.LightOnlyAtGroundPoint)
        {
            style = style with { GroundPoint = style.GroundPoint + _drawOffset };
        }

        if (style.Mode == SpriteDrawMode.Blur && (size.X <= 0f || size.Y <= 0f))
        {
            return;
        }

        QueueWhatStyleReads(style);
        _isSilhouetteQueued |= style.Mode is SpriteDrawMode.SilhouetteMask or SpriteDrawMode.Silhouette;
        var corners = ReserveQuad(texture);
        var vertexStyle = style.ToVertexStyle();
        var readsPastItsTexel = style.Mode is SpriteDrawMode.Churn or SpriteDrawMode.Blur;
        var sourceBounds = readsPastItsTexel ? SpriteEffectSourceBounds.Within(normalizedSource, new Point(texture.Width, texture.Height)) : default;
        if (style.Mode == SpriteDrawMode.Churn)
        {
            vertexStyle = vertexStyle with { ModeParameter = texture.LevelCount > 1 ? SpriteEffectVertexStyle.MipLevelOf(normalizedSource.Z * texture.Width, size.X) : (byte)0 };
        }
        else if (style.Mode == SpriteDrawMode.Blur)
        {
            vertexStyle = vertexStyle with { ModeParameter = SpriteEffectVertexStyle.BlurParameterOf(style.ModeParameter, normalizedSource.Z * texture.Width, size.X, texture.LevelCount > 1) };
            (size, normalizedOrigin, normalizedSource) = SpriteEffectQuads.Grown(size, normalizedOrigin, normalizedSource, style.ModeParameter);
        }

        SpriteEffectQuads.Write(corners, position + _drawOffset, size, rotation, normalizedOrigin, normalizedSource, color, effects, vertexStyle, _vertexClip);
        if (readsPastItsTexel)
        {
            SpriteEffectQuads.Bound(corners, sourceBounds);
        }

        if (_textSlant != 0f)
        {
            SpriteEffectQuads.Slant(corners, _textSlant, _textSlantBaselineY);
        }

        if (style.Mode != SpriteDrawMode.SilhouetteMask && _clipRectangle is { } clip && SpriteEffectQuads.LiesOutside(corners, clip))
        {
            _quadCount--;
            _textures[_quadCount] = null!;
        }
    }

    /// <summary>Makes the glow or tile overlay style reads the queued one, first drawing what is queued when that reads a different one.</summary>
    private void QueueWhatStyleReads(SpriteDrawStyle style)
    {
        var readsTileOverlay = style.Mode == SpriteDrawMode.TileOverlay;
        var readsGlow = style.Glow != SpriteGlow.None || style.LitByLight || style.Mode is SpriteDrawMode.Churn or SpriteDrawMode.AreaIndicator;
        var isTileOverlayQueued = !readsTileOverlay || _queuedTileOverlayVersion == _placementVersion;
        var isGlowQueued = !readsGlow || _queuedGlowVersion == _placementVersion;
        if (isTileOverlayQueued && isGlowQueued)
        {
            return;
        }

        if ((!isTileOverlayQueued && _queuedTileOverlayVersion != NothingRead) || (!isGlowQueued && _queuedGlowVersion != NothingRead))
        {
            Flush();
        }

        if (readsTileOverlay)
        {
            _queuedTileOverlay = _tileOverlay;
            _queuedTileOverlayDrawOffset = _placementDrawOffset;
            _queuedTileOverlayVersion = _placementVersion;
        }

        if (readsGlow)
        {
            _queuedGlow = _glow;
            _queuedGlowDrawOffset = _placementDrawOffset;
            _queuedGlowVersion = _placementVersion;
        }
    }

    /// <summary>The next quad's four corners, after recording its texture.</summary>
    /// <exception cref="InvalidOperationException">No Begin is open.</exception>
    private Span<SpriteEffectVertex> ReserveQuad(Texture2D texture)
    {
        if (!_isDrawing)
        {
            throw new InvalidOperationException("SpriteEffectBatch draws only between Begin and End.");
        }

        if (_quadCount == _textures.Length)
        {
            Array.Resize(ref _textures, _textures.Length * 2);
            Array.Resize(ref _vertices, _vertices.Length * 2);
        }

        _textures[_quadCount] = texture;
        var corners = _vertices.AsSpan(_quadCount * SpriteEffectQuads.VerticesPerQuad, SpriteEffectQuads.VerticesPerQuad);
        _quadCount++;
        return corners;
    }

    private void Flush()
    {
        if (_quadCount == 0)
        {
            return;
        }

        var graphicsDevice = GraphicsDevice;
        var viewport = graphicsDevice.Viewport;
        _matrixTransform.SetValue(Matrix.CreateOrthographicOffCenter(0f, viewport.Width, viewport.Height, 0f, 0f, 1f));
        var glow = _queuedGlowVersion != NothingRead ? _queuedGlow : SpriteEffectGlow.None;
        _glowTexture.SetValue(glow.Texture ?? _noGlowTexture);
        var glowTransform = !glow.IsPlaced ? default : glow.Transform.AfterOffset(_queuedGlowDrawOffset);
        _glowTransformX.SetValue(glowTransform.RowX);
        _glowTransformY.SetValue(glowTransform.RowY);
        _glowTexelSize.SetValue(!glow.IsPlaced ? Vector2.One : Vector2.One / glow.TextureSize);
        _lightTexture.SetValue(glow.Texture is not null && glow.LightTexture is { } lightTexture ? lightTexture : _whiteTexture);
        _churnTexture.SetValue(glow.Texture is not null && glow.Churn.Texture is { } churnTexture ? churnTexture : _noGlowTexture);
        _churnFirstTile.SetValue(glow.Churn.WrappedFirstTile);
        _churnPhase.SetValue(glow.Churn.Phase);
        _areaTexture.SetValue(glow.Area.Texture ?? _noGlowTexture);
        _areaSolidColor.SetValue(glow.Area.SolidColor.ToVector3());
        _areaDashedColor.SetValue(glow.Area.DashedColor.ToVector3());
        _areaThinColor.SetValue(glow.Area.ThinColor.ToVector3());
        _areaRingPhase.SetValue(glow.Area.RingPhase);
        _areaHatching.SetValue(glow.Area.IsHatched ? 1f : 0f);
        var tileOverlay = _queuedTileOverlayVersion != NothingRead ? _queuedTileOverlay : SpriteEffectTileOverlay.None;
        _tileOverlayTexture.SetValue(tileOverlay.Texture ?? _noGlowTexture);
        var tileOverlayTransform = tileOverlay.Texture is null ? new SpriteEffectTileTransform(Vector3.UnitX, Vector3.UnitY) : tileOverlay.Transform.AfterOffset(_queuedTileOverlayDrawOffset);
        _tileOverlayTransformX.SetValue(tileOverlayTransform.RowX);
        _tileOverlayTransformY.SetValue(tileOverlayTransform.RowY);
        _tileOverlayTilePixels.SetValue(tileOverlay.Texture is null ? Vector2.One : tileOverlay.TilePixels);
        _tileOverlayRise.SetValue(tileOverlay.Texture is null ? new Vector3(0f, 1f, 1f) : tileOverlay.Rise);
        _tileOverlayTexelSize.SetValue(tileOverlay.Texture is null ? Vector2.One : Vector2.One / tileOverlay.TextureSize);

        graphicsDevice.BlendState = BlendState.AlphaBlend;
        graphicsDevice.DepthStencilState = DepthStencilState.None;
        graphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
        _pass.Apply();
        graphicsDevice.SamplerStates[0] = SamplerState.PointClamp;
        var samplesSmoothly = false;
        graphicsDevice.SetVertexBuffer(_vertexBuffer);
        graphicsDevice.Indices = _indexBuffer;

        for (var bufferStart = 0; bufferStart < _quadCount; bufferStart += QuadsPerDrawBuffer)
        {
            var bufferQuads = Math.Min(QuadsPerDrawBuffer, _quadCount - bufferStart);
            _vertexBuffer.SetData(_vertices, bufferStart * SpriteEffectQuads.VerticesPerQuad, bufferQuads * SpriteEffectQuads.VerticesPerQuad, SetDataOptions.Discard);

            var bufferTextures = new ReadOnlySpan<Texture2D>(_textures, bufferStart, bufferQuads);
            for (var runStart = 0; runStart < bufferQuads;)
            {
                var runLength = SpriteEffectQuads.RunLength(bufferTextures, runStart);
                var texture = bufferTextures[runStart];
                if (_isSilhouetteQueued)
                {
                    var mode = ModeOf(bufferStart + runStart);
                    runLength = RunLengthInMode(bufferStart + runStart, runLength, mode);
                    ApplySilhouetteStates(graphicsDevice, mode);
                }

                if (texture.LevelCount > 1 != samplesSmoothly)
                {
                    samplesSmoothly = texture.LevelCount > 1;
                    graphicsDevice.SamplerStates[0] = samplesSmoothly ? SamplerState.LinearClamp : SamplerState.PointClamp;
                }

                graphicsDevice.Textures[0] = texture;
                graphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, runStart * SpriteEffectQuads.VerticesPerQuad, 0, runLength * SpriteEffectQuads.VerticesPerQuad, 0, runLength * 2);
                runStart += runLength;
            }
        }

        Array.Clear(_textures, 0, _quadCount);
        _quadCount = 0;
        if (_isSilhouetteQueued)
        {
            graphicsDevice.BlendState = BlendState.AlphaBlend;
            graphicsDevice.DepthStencilState = DepthStencilState.None;
            _isSilhouetteQueued = false;
        }
        else
        {
            _isWritingSilhouetteMask = false;
        }

        _queuedGlowVersion = NothingRead;
        _queuedTileOverlayVersion = NothingRead;
    }

    private SpriteDrawMode ModeOf(int quad) => (SpriteDrawMode)_vertices[quad * SpriteEffectQuads.VerticesPerQuad].Style.Mode;

    /// <summary>How many of the runLength quads from firstQuad are drawn under the same silhouette states as mode.</summary>
    private int RunLengthInMode(int firstQuad, int runLength, SpriteDrawMode mode)
    {
        var length = 1;
        while (length < runLength && SilhouetteStateOf(ModeOf(firstQuad + length)) == SilhouetteStateOf(mode))
        {
            length++;
        }

        return length;
    }

    /// <summary>mode when it is drawn under states of its own, else Plain.</summary>
    private static SpriteDrawMode SilhouetteStateOf(SpriteDrawMode mode) =>
        mode is SpriteDrawMode.SilhouetteMask or SpriteDrawMode.Silhouette ? mode : SpriteDrawMode.Plain;

    private void ApplySilhouetteStates(GraphicsDevice graphicsDevice, SpriteDrawMode mode)
    {
        var writesMask = mode == SpriteDrawMode.SilhouetteMask;
        if (writesMask && !_isWritingSilhouetteMask)
        {
            graphicsDevice.Clear(ClearOptions.Stencil, Color.Transparent, 1f, 0);
        }

        _isWritingSilhouetteMask = writesMask;
        graphicsDevice.BlendState = writesMask ? NoColor : BlendState.AlphaBlend;
        graphicsDevice.DepthStencilState = writesMask ? WriteSilhouetteMask : mode == SpriteDrawMode.Silhouette ? InsideSilhouetteMask : DepthStencilState.None;
    }

    /// <summary>A white disc filling its square, with mip levels, so it is sampled smoothly at whatever size it is drawn.</summary>
    private static Texture2D DiscTexture(GraphicsDevice graphicsDevice)
    {
        const float Radius = DiscTextureSide / 2f;
        var texels = new Color[DiscTextureSide * DiscTextureSide];
        for (var y = 0; y < DiscTextureSide; y++)
        {
            for (var x = 0; x < DiscTextureSide; x++)
            {
                var distance = new Vector2(x + 0.5f - Radius, y + 0.5f - Radius).Length();
                var coverage = System.Math.Clamp(Radius - distance + 0.5f, 0f, 1f);
                texels[y * DiscTextureSide + x] = new Color((byte)255, (byte)255, (byte)255, (byte)MathF.Round(coverage * byte.MaxValue));
            }
        }

        return SmoothTextures.WithMipmaps(graphicsDevice, texels, DiscTextureSide, DiscTextureSide);
    }

    private static Texture2D DiamondTexture(GraphicsDevice graphicsDevice)
    {
        var texels = new Color[DiamondTextureWidth * DiamondTextureHeight];
        const float HalfWidth = DiamondTextureWidth / 2f;
        const float HalfHeight = DiamondTextureHeight / 2f;
        for (var y = 0; y < DiamondTextureHeight; y++)
        {
            for (var x = 0; x < DiamondTextureWidth; x++)
            {
                var inside = MathF.Abs(x + 0.5f - HalfWidth) / HalfWidth + MathF.Abs(y + 0.5f - HalfHeight) / HalfHeight < 1f;
                texels[y * DiamondTextureWidth + x] = inside ? Color.White : Color.Transparent;
            }
        }

        var texture = new Texture2D(graphicsDevice, DiamondTextureWidth, DiamondTextureHeight);
        texture.SetData(texels);
        return texture;
    }
}
