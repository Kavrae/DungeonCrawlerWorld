// The map's sprite effect, drawn through SpriteEffectBatch: SpriteEffectVertex in (position, colour, texture coordinate,
// style flags, ground point), the sprite's texel times its colour out -- what SpriteBatch's default effect draws -- or a glyph's
// outline when the style asks (StyleFlags.z), shaded by the style's mode (StyleFlags.x, a SpriteDrawMode value), then lit by the
// glow texture as the style asks (StyleFlags.y, a SpriteGlow value; GroundPoint the ground point). The flags arrive as bytes
// normalized to [0, 1] and are scaled back to whole values once per vertex; every comparison of one allows half a step either
// side, so interpolation can never tip it. VertexVersion is checked against SpriteEffectVertex.Version when a content file
// overrides this effect (SpriteEffectService).
//
// Outlined text is two draws per glyph instead of ContrastTextRenderer's nine, in the nine's order: every glyph's outline
// layer, then every glyph's fill (so no glyph's outline covers its neighbour's fill). An outline layer is drawn from a quad grown
// by a texel on every side and is black covering what the 8 neighbouring texels cover together at the draw's alpha -- exactly
// what eight overlapping black copies a pixel apart compound to, faded or not. Neighbours are one texel apart, read from the
// texture coordinate's change per screen pixel, so the outline is a screen pixel wide at whatever size the glyph is drawn.
// The neighbour loops are unrolled: eight independent reads, the centre left out at compile time.
//
// The glow texture holds one texel per tile, premultiplied (SpriteEffectGlow). GlowTransformX and GlowTransformY are the rows
// of an affine map from a draw position to texel coordinates (each dotted with (x, y, 1)), so any projection's grid reads it
// and a tile's centre lands on its texel's centre; the texture is read with linear filtering, so light shades smoothly across
// tiles. The mapping is affine, so the vertex shader applies it to the read point
// (the pixel itself, or the draw's ground point) and the pixel shader receives texel coordinates; GlowTexelSize is one
// texel in texture coordinates. Where the tile under the read point has no glow, nothing is lit, so the light never spreads
// past the last tile it reaches.
//
// A fade (FadeInwardMode, FadeOutwardMode) is a glow drawn as one quad of the unit rectangle, so the texture coordinate runs
// 0-1 across it: a pixel's distance to the quad's edge in screen pixels is that coordinate's distance to 0 or 1 over its change
// per pixel. The draw's colour fades linearly over StyleFlags.w pixels -- full at the start, nothing at the depth: inward from a
// pixel inside the edge (a window's 1 px border sits on it) to a clear area the depth further in, outward from the rectangle
// the quad was grown around, which stays clear. Distance to the clear area or the rectangle is Euclidean, so a fade's corners
// are rounded: outward, its outer edge; inward, the clear area's.
//
// Every draw carries a clip rectangle in draw space (ClipRectangle: left, top inclusive; right, bottom exclusive), and the
// pixel shader discards a pixel outside it -- how a scrolled element clips its content without ending the batch. The vertex
// shader turns it into four distances from the vertex to its edges, which interpolate exactly across the quad; the pixel
// shader discards on the nearest (a temporary: MojoShader refuses a discard straight from an input register).
//
// The tile overlay (TileOverlayMode, SpriteEffectTileOverlay) is drawn as one quad over a grid of tiles, and each pixel shows
// its tile's layers instead of a texel: TileOverlayTransformX and TileOverlayTransformY map draw space to tile coordinates as
// the glow's rows do (the texture's first tile spans [0, 1)), TileOverlayTilePixels is a tile's size on screen along each
// axis, TileOverlayRise the direction down the screen in tile coordinates (xy, a point's dot with it 0 at the tile's top and
// 1 at its bottom) and the tile's height on screen (z), and the tile's
// TileOverlayTexelsPerTile texels, read point-sampled, are its wash, its fills (from the tile's lowest point on screen up to
// their fraction, the top edge anti-aliased over a pixel), its ring (an inward fade, as FadeInwardMode's) and the fractions
// -- premultiplied, laid over each other in that order.
//
// A draw whose flags (StyleFlags.z) hold LitByLightFlag is multiplied by the light texture (SpriteEffectGlow.LightTexture), read at the
// same texel coordinates as the glow, after the glow: its colour is the light, its alpha how fully the draw's colours show (grey
// at none, for a remembered tile). A tile whose own texel isn't opaque is read as that texel alone, never filtered, so light never
// spreads onto a tile it doesn't reach. With no light texture the batch binds one white texel, so the flag changes nothing.
//
// A shadow (ShadowMode) is a darkening the glow cancels: the texel times its colour, scaled by one minus the glow's strength
// under the pixel (its alpha, how far Lit replaces a colour with the light), and never lit. Full where no glow reaches, thinner
// under weak light, gone under the brightest. Lit by the light too, a shadow is scaled by its brightness, so none is drawn
// where nothing lights the ground.
//
// A silhouette (SilhouetteMode) is the draw's colour at the texel's alpha: a sprite's flat shape, its own colours gone. The batch
// draws it only where the stencil is set, by the draws of what hides it (SilhouetteMaskMode): those write no colour, and a pixel
// is discarded where the texel's alpha is under SilhouetteMaskMinimumAlpha, so a soft shadow around a sprite hides nothing.
//
// Every draw carries the part of its texture it may read (SourceBounds: left, top, right, bottom in texture coordinates, half a
// texel in), so a mode that reads away from the pixel's own texel never picks up the next sprite on the sheet. Only
// ChurnMode's and BlurMode's draws fill it in.
//
// Churned ground (ChurnMode) is a floor's picture drawn again, broken into clods: the ground is divided into cells around points
// that circle in place, ChurnClodsPerTile to a tile, each cell showing the picture shifted by its own amount, with dark earth
// between them. ChurnTexture, one texel per tile over the glow's grid, is how churned each tile is; read filtered and cut at
// half, a churned tile is a soft-edged patch that never leaves its tile, and churned tiles side by side are one patch. The cells
// are laid out from the map's own tiles (ChurnFirstTile, the map tile of the first texel, wrapped at ChurnPeriodTiles), so they
// stay put as the camera moves. ChurnPhase runs 0 to 1 over a cycle and every motion is a whole number of turns of it. A draw's
// StyleFlags.w is the mip level its picture is read at, in ChurnMipLevelSteps to a level.

// Sound waves (SoundWavesMode) are rings spreading from the middle of the unit rectangle to its edge, an ellipse on a rectangle
// that isn't square: SoundWaveRings of them at once, each a crest with a tail behind it, fading as it spreads. StyleFlags.w is
// how far through a cycle they are, in SoundWavePhaseSteps to a cycle, and each cycle carries a ring to where the next one was.

// A blur (BlurMode) is a Gaussian of 5x5 reads reaching the draw's radius each way, everything outside the sprite's cell counting as
// clear. The batch grows the quad by the radius so the blur has room to spread, and packs StyleFlags.w: the radius in screen
// pixels, plus BlurMipLevelStride for each half mip level the reads are taken at, so a much larger picture leaves no gaps
// between them.

// An area indicator (AreaIndicatorMode, SpriteEffectArea) marks areas of whole tiles on the ground, over the glow's grid, as one
// quad. Each area is one of three looks, a channel of AreaTexture each: solid (red), dashed (green), thin (blue). A texel holds how
// many tiles deep its tile is in each, 0 outside and AreaDepthLevels at most, and its alpha whether the tile is drawn on at all.
// A pixel's distance to its area's edge is the least, over its tile and the eight around it, of the distance to that tile plus
// how deep it is, which agrees where two tiles meet; distances to tiles outside are also taken in screen pixels, so the line is as wide in
// every projection. The area is the glow under it, in the light, and over that the looks, unlit: a line, a gradient inside it, and a ring that
// crosses AreaRingReach tiles in the first half of a cycle (AreaRingPhase, 0 to 1), outward for solid and inward for dashed.
// Dashes run along x + y, which along either grid axis is the way along the edge, so they keep to their tiles as the camera moves.
// With AreaHatching at 1 the dashed look is a hatched one instead: a solid line, its rings outward, and diagonal stripes over the
// whole area, one for each whole step of the tile position along AreaHatchStep, which is 45 degrees on screen in the isometric view.

float4x4 MatrixTransform;
float VertexVersion = 10;
float3 GlowTransformX;
float3 GlowTransformY;
float2 GlowTexelSize;
float3 TileOverlayTransformX;
float3 TileOverlayTransformY;
float2 TileOverlayTilePixels;
float3 TileOverlayRise;
float2 TileOverlayTexelSize;
float2 ChurnFirstTile;
float ChurnPhase;
float3 AreaSolidColor;
float3 AreaDashedColor;
float3 AreaThinColor;
float AreaRingPhase;
float AreaHatching;

static const float DesaturateMode = 1;
static const float FadeInwardMode = 2;
static const float FadeOutwardMode = 3;
static const float TileOverlayMode = 4;
static const float ShadowMode = 5;
static const float SilhouetteMode = 6;
static const float ChurnMode = 7;
static const float SoundWavesMode = 8;
static const float SoundWaveRings = 2;
static const float SoundWavePhaseSteps = 256;
static const float BlurMode = 9;
static const float BlurMipLevelStride = 16;
static const float BlurFalloff = 0.4;
static const float AreaIndicatorMode = 10;
static const float AreaDepthLevels = 3;
static const float AreaLinePixels = 2;
static const float AreaLineOpacity = 0.85;
static const float AreaThinLinePixels = 1;
static const float AreaThinLineOpacity = 0.55;
static const float AreaDashesPerTile = 2;
static const float AreaDashFill = 0.6;
static const float AreaGradientTiles = 0.5;
static const float AreaGradientOpacity = 0.45;
static const float AreaGradientInnerOpacity = 0.1;
static const float AreaRingReach = 2;
static const float AreaRingHalfWidth = 0.35;
static const float AreaRingOpacity = 0.3;
static const float2 AreaHatchStep = float2(3, -1);
static const float AreaHatchFill = 0.35;
static const float AreaHatchOpacity = 0.4;
static const float SilhouetteMaskMode = 11;
static const float SilhouetteMaskMinimumAlpha = 48.0 / 255;
static const float ChurnPeriodTiles = 64;
static const float ChurnClodsPerTile = 3;
static const float ChurnMipLevelSteps = 16;
static const float3 ChurnEarthColor = float3(0.09, 0.06, 0.04);
static const float FullTurn = 6.2831853;
static const float TileOverlayTexelsPerTile = 5;
static const float TileOverlayWashTexel = 0;
static const float TileOverlayFirstFillTexel = 1;
static const float TileOverlayRingTexel = 3;
static const float TileOverlayFractionsTexel = 4;
static const float NoGlow = 0;
static const float GlowAtPixel = 1;
static const float GlowAtGroundPoint = 2;
static const float GlowLightOnlyAtGroundPoint = 3;
static const float OutlineOnlyFlag = 1;
static const float LitByLightFlag = 2;
static const float StyleFlagScale = 255;
static const float3 LuminanceWeights = float3(0.299, 0.587, 0.114);

sampler SpriteSampler : register(s0);

texture GlowTexture;
sampler GlowSampler : register(s1) = sampler_state
{
    Texture = <GlowTexture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = None;
    AddressU = Clamp;
    AddressV = Clamp;
};

texture LightTexture;
sampler LightSampler : register(s3) = sampler_state
{
    Texture = <LightTexture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = None;
    AddressU = Clamp;
    AddressV = Clamp;
};

texture TileOverlayTexture;
sampler TileOverlaySampler : register(s2) = sampler_state
{
    Texture = <TileOverlayTexture>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = None;
    AddressU = Clamp;
    AddressV = Clamp;
};

texture ChurnTexture;
sampler ChurnSampler : register(s4) = sampler_state
{
    Texture = <ChurnTexture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = None;
    AddressU = Clamp;
    AddressV = Clamp;
};

texture AreaTexture;
sampler AreaSampler : register(s5) = sampler_state
{
    Texture = <AreaTexture>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = None;
    AddressU = Clamp;
    AddressV = Clamp;
};

struct SpriteVertex
{
    float4 Position : POSITION0;
    float4 Color : COLOR0;
    float2 TexCoord : TEXCOORD0;
    float4 StyleFlags : TEXCOORD1;
    float2 GroundPoint : TEXCOORD2;
    float4 ClipRectangle : TEXCOORD3;
    float4 SourceBounds : TEXCOORD4;
};

struct ShadedVertex
{
    float4 Position : POSITION0;
    float4 Color : COLOR0;
    float2 TexCoord : TEXCOORD0;
    float4 Style : TEXCOORD1;
    float2 GlowTexel : TEXCOORD2;
    float4 ClipDistances : TEXCOORD3;
    float2 OverlayTile : TEXCOORD4;
    float4 SourceBounds : TEXCOORD5;
};

bool Is(float flag, float value)
{
    return abs(flag - value) < 0.5;
}

ShadedVertex TransformSprite(SpriteVertex input)
{
    ShadedVertex output;
    output.Position = mul(input.Position, MatrixTransform);
    output.Color = input.Color;
    output.TexCoord = input.TexCoord;
    output.Style = round(input.StyleFlags * StyleFlagScale);

    float2 glowReadPoint = output.Style.y > GlowAtPixel + 0.5 ? input.GroundPoint : input.Position.xy;
    output.GlowTexel = float2(dot(GlowTransformX, float3(glowReadPoint, 1)), dot(GlowTransformY, float3(glowReadPoint, 1)));
    output.ClipDistances = float4(input.Position.xy - input.ClipRectangle.xy, input.ClipRectangle.zw - input.Position.xy);
    output.OverlayTile = float2(dot(TileOverlayTransformX, float3(input.Position.xy, 1)), dot(TileOverlayTransformY, float3(input.Position.xy, 1)));
    output.SourceBounds = input.SourceBounds;
    return output;
}

float4 GlowAt(float2 glowTexel)
{
    float4 ownTile = tex2Dlod(GlowSampler, float4((floor(glowTexel) + 0.5) * GlowTexelSize, 0, 0));
    if (ownTile.a <= 0)
    {
        return float4(0, 0, 0, 0);
    }

    return tex2Dlod(GlowSampler, float4(glowTexel * GlowTexelSize, 0, 0));
}

bool HasFlag(float flags, float flag)
{
    return fmod(floor(flags / flag + 0.25), 2) > 0.5;
}

float4 LightAt(float2 glowTexel)
{
    float4 ownTile = tex2Dlod(LightSampler, float4((floor(glowTexel) + 0.5) * GlowTexelSize, 0, 0));
    if (ownTile.a < 1)
    {
        return ownTile;
    }

    return tex2Dlod(LightSampler, float4(glowTexel * GlowTexelSize, 0, 0));
}

float4 InLight(float4 shaded, float4 light)
{
    shaded.rgb = lerp(dot(shaded.rgb, LuminanceWeights), shaded.rgb, light.a) * light.rgb;
    return shaded;
}

float4 Lit(float4 shaded, float4 glow)
{
    shaded.rgb = shaded.rgb * (1 - glow.a) + glow.rgb * shaded.a;
    return shaded;
}

float4 OutlineOf(float2 texCoord, float2 texelAcross, float2 texelDown, float alpha)
{
    float clear = 1;
    [unroll] for (int down = -1; down <= 1; down++)
    {
        [unroll] for (int across = -1; across <= 1; across++)
        {
            if (across != 0 || down != 0)
            {
                clear *= 1 - alpha * tex2Dlod(SpriteSampler, float4(texCoord + across * texelAcross + down * texelDown, 0, 0)).a;
            }
        }
    }

    return float4(0, 0, 0, 1 - clear);
}

float InwardFadeAt(float2 pixelsFromEdges, float depthPixels)
{
    float pixelsOutsideClearArea = length(max(depthPixels + 1 - pixelsFromEdges, 0));
    return min(pixelsFromEdges.x, pixelsFromEdges.y) > 1 && pixelsOutsideClearArea > 0 ? saturate((pixelsOutsideClearArea + 0.5) / depthPixels) : 0;
}

float FadeOf(float2 texCoord, float2 texelAcross, float2 texelDown, float mode, float depthPixels)
{
    float2 texCoordPerPixel = float2(length(float2(texelAcross.x, texelDown.x)), length(float2(texelAcross.y, texelDown.y)));
    float2 pixelsFromEdges = min(texCoord, 1 - texCoord) / max(texCoordPerPixel, 0.000001);
    if (Is(mode, FadeInwardMode))
    {
        return InwardFadeAt(pixelsFromEdges, depthPixels);
    }

    float pixelsOutsideRectangle = length(max(depthPixels - pixelsFromEdges, 0));
    return pixelsOutsideRectangle > 0 ? saturate(1 - (pixelsOutsideRectangle - 0.5) / depthPixels) : 0;
}

float4 TileOverlayTexelAt(float2 tile, float texelIndex)
{
    float2 texel = float2(tile.x * TileOverlayTexelsPerTile + texelIndex + 0.5, tile.y + 0.5);
    return tex2Dlod(TileOverlaySampler, float4(texel * TileOverlayTexelSize, 0, 0));
}

float4 Over(float4 top, float4 under)
{
    return top + under * (1 - top.a);
}

float4 TileOverlayAt(float2 overlayTile)
{
    float2 tile = floor(overlayTile);
    float2 withinTile = overlayTile - tile;
    float2 tilePixels = TileOverlayTilePixels;
    float4 fractions = TileOverlayTexelAt(tile, TileOverlayFractionsTexel);
    float pixelsAboveBottom = (1 - dot(withinTile, TileOverlayRise.xy)) * TileOverlayRise.z;

    float4 shaded = TileOverlayTexelAt(tile, TileOverlayWashTexel);
    shaded = Over(TileOverlayTexelAt(tile, TileOverlayFirstFillTexel) * saturate(fractions.x * TileOverlayRise.z - pixelsAboveBottom + 0.5), shaded);
    shaded = Over(TileOverlayTexelAt(tile, TileOverlayFirstFillTexel + 1) * saturate(fractions.y * TileOverlayRise.z - pixelsAboveBottom + 0.5), shaded);

    float ringDepthPixels = round(fractions.z * StyleFlagScale);
    if (ringDepthPixels > 0)
    {
        shaded = Over(TileOverlayTexelAt(tile, TileOverlayRingTexel) * InwardFadeAt(min(withinTile, 1 - withinTile) * tilePixels, ringDepthPixels), shaded);
    }

    return shaded;
}

float2 HashesOf(float2 clod)
{
    clod = fmod(clod + ChurnPeriodTiles * ChurnClodsPerTile, ChurnPeriodTiles * ChurnClodsPerTile);
    float3 mixed = frac(clod.xyx * float3(0.1031, 0.1030, 0.0973));
    mixed += dot(mixed, mixed.yzx + 33.33);
    return frac((mixed.xx + mixed.yz) * mixed.zy);
}

float4 ChurnedFloor(float2 texCoord, float4 sourceBounds, float mipLevel, float2 gridTile, float4 color)
{
    float strength = smoothstep(0.5, 0.85, tex2Dlod(ChurnSampler, float4(gridTile * GlowTexelSize, 0, 0)).a);
    float ownAlpha = tex2Dlod(SpriteSampler, float4(texCoord, 0, mipLevel)).a;

    float2 position = (gridTile + ChurnFirstTile) * ChurnClodsPerTile;
    float2 ownClod = floor(position);
    float nearest = 8;
    float secondNearest = 8;
    float2 clodHashes = 0;
    [unroll] for (int down = -1; down <= 1; down++)
    {
        [unroll] for (int across = -1; across <= 1; across++)
        {
            float2 clod = ownClod + float2(across, down);
            float2 hashes = HashesOf(clod);
            float distanceToClod = length(clod + 0.5 + 0.32 * sin(FullTurn * (ChurnPhase + hashes)) - position);
            secondNearest = min(secondNearest, max(nearest, distanceToClod));
            clodHashes = distanceToClod < nearest ? hashes : clodHashes;
            nearest = min(nearest, distanceToClod);
        }
    }

    float heave = sin(FullTurn * (ChurnPhase + clodHashes.x + clodHashes.y));
    float2 shift = ((clodHashes - 0.5) * 0.4 + 0.04 * heave) * (sourceBounds.zw - sourceBounds.xy);
    float4 clodTexel = tex2Dlod(SpriteSampler, float4(clamp(texCoord + shift, sourceBounds.xy, sourceBounds.zw), 0, mipLevel)) * color;
    float3 ground = (clodTexel.rgb + ChurnEarthColor * (1 - clodTexel.a)) * (0.9 + 0.2 * heave);
    ground = lerp(ChurnEarthColor, ground, smoothstep(0.04, 0.2, secondNearest - nearest));
    return float4(ground, 1) * (ownAlpha * strength);
}

float4 Blurred(float2 texCoord, float4 sourceBounds, float2 texelAcross, float2 texelDown, float packedRadius)
{
    float mipLevel = floor(packedRadius / BlurMipLevelStride) / 2;
    float readSpacing = fmod(packedRadius, BlurMipLevelStride) / 2;
    float4 total = 0;
    float totalWeight = 0;
    [unroll] for (int down = -2; down <= 2; down++)
    {
        [unroll] for (int across = -2; across <= 2; across++)
        {
            float weight = exp(-BlurFalloff * (across * across + down * down));
            float2 readAt = texCoord + (across * texelAcross + down * texelDown) * readSpacing;
            float2 inside = step(sourceBounds.xy, readAt) * step(readAt, sourceBounds.zw);
            total += tex2Dlod(SpriteSampler, float4(readAt, 0, mipLevel)) * (weight * inside.x * inside.y);
            totalWeight += weight;
        }
    }

    return total / totalWeight;
}

float SoundWavesAt(float2 texCoord, float phase)
{
    float radius = length(texCoord * 2 - 1);
    float behindCrest = frac(radius * SoundWaveRings - phase);
    float crest = smoothstep(0.35, 0.85, behindCrest) * (1 - smoothstep(0.85, 1, behindCrest));
    return crest * smoothstep(1, 0.35, radius);
}

float4 AreaTexelAt(float2 tile)
{
    return tex2Dlod(AreaSampler, float4((tile + 0.5) * GlowTexelSize, 0, 0));
}

float3 AreaRingsAt(float3 tilesFromEdge)
{
    float progress = saturate(AreaRingPhase * 2);
    float3 ringAt = float3(1 - progress, lerp(progress, 1 - progress, AreaHatching), 0) * AreaRingReach;
    float3 band = saturate(1 - abs(tilesFromEdge - ringAt) / AreaRingHalfWidth);
    return band * band * (3 - 2 * band) * (saturate(progress * 4) * saturate((1 - progress) * 4) * AreaRingOpacity);
}

float4 AreaIndicatorAt(float2 gridTile, float2 tilesPerPixel)
{
    float2 tile = floor(gridTile);
    float2 withinTile = gridTile - tile;
    float4 ownTexel = AreaTexelAt(tile);
    float3 ownDepth = round(ownTexel.rgb * AreaDepthLevels);
    float3 tilesFromEdge = ownDepth;
    float3 pixelsFromEdge = 1000;
    [unroll] for (int down = -1; down <= 1; down++)
    {
        [unroll] for (int across = -1; across <= 1; across++)
        {
            if (across != 0 || down != 0)
            {
                float3 depth = round(AreaTexelAt(tile + float2(across, down)).rgb * AreaDepthLevels);
                float2 toTile = float2(across == 0 ? 0 : across > 0 ? 1 - withinTile.x : withinTile.x, down == 0 ? 0 : down > 0 ? 1 - withinTile.y : withinTile.y);
                tilesFromEdge = min(tilesFromEdge, length(toTile) + depth);
                pixelsFromEdge = min(pixelsFromEdge, length(toTile / tilesPerPixel) + depth * 1000);
            }
        }
    }

    float3 isInside = saturate(ownDepth);
    float3 lineWidth = float3(AreaLinePixels, AreaLinePixels, AreaThinLinePixels);
    float3 lines = saturate(pixelsFromEdge + 0.5) * saturate(lineWidth + 0.5 - pixelsFromEdge) * float3(AreaLineOpacity, AreaLineOpacity, AreaThinLineOpacity);
    float alongDash = abs(frac((gridTile.x + gridTile.y) * AreaDashesPerTile) - 0.5) / AreaDashesPerTile;
    lines.y *= max(AreaHatching, saturate((AreaDashFill / 2 / AreaDashesPerTile - alongDash) / max(tilesPerPixel.x, tilesPerPixel.y) + 0.5));

    float3 gradients = tilesFromEdge < AreaGradientTiles
        ? lerp(AreaGradientOpacity, AreaGradientInnerOpacity, tilesFromEdge / AreaGradientTiles)
        : AreaGradientInnerOpacity * saturate((1 - tilesFromEdge) / (1 - AreaGradientTiles));
    gradients *= float3(1, 1 - isInside.x, 0);

    float fromStripe = abs(frac(dot(gridTile, AreaHatchStep)) - 0.5);
    float stripes = saturate((AreaHatchFill / 2 - fromStripe) / length(AreaHatchStep * tilesPerPixel) + 0.5);
    float3 fills = saturate(gradients + AreaRingsAt(tilesFromEdge));
    fills.y = max(fills.y, stripes * AreaHatchOpacity * AreaHatching);
    float3 strengths = max(lines, fills) * isInside;
    float4 shaded = InLight(GlowAt(gridTile), LightAt(gridTile));
    shaded = Over(float4(AreaThinColor, 1) * strengths.z, shaded);
    shaded = Over(float4(AreaDashedColor, 1) * strengths.y, shaded);
    shaded = Over(float4(AreaSolidColor, 1) * strengths.x, shaded);
    return shaded * step(0.5, ownTexel.a);
}

float4 ShadeSprite(ShadedVertex input) : COLOR0
{
    clip(min(min(input.ClipDistances.x, input.ClipDistances.y), min(input.ClipDistances.z, input.ClipDistances.w)));

    float2 texelAcross = ddx(input.TexCoord);
    float2 texelDown = ddy(input.TexCoord);
    float2 glowTexelAcross = ddx(input.GlowTexel);
    float2 glowTexelDown = ddy(input.GlowTexel);
    float4 texel = tex2D(SpriteSampler, input.TexCoord);
    float4 shaded = texel * input.Color;
    clip(Is(input.Style.x, SilhouetteMaskMode) ? texel.a - SilhouetteMaskMinimumAlpha : 1);

    if (HasFlag(input.Style.z, OutlineOnlyFlag))
    {
        shaded = OutlineOf(input.TexCoord, texelAcross, texelDown, input.Color.a);
    }

    [branch] if (Is(input.Style.x, ChurnMode))
    {
        shaded = ChurnedFloor(input.TexCoord, input.SourceBounds, input.Style.w / ChurnMipLevelSteps, input.GlowTexel, input.Color);
    }
    else if (Is(input.Style.x, AreaIndicatorMode))
    {
        return AreaIndicatorAt(input.GlowTexel, float2(length(float2(glowTexelAcross.x, glowTexelDown.x)), length(float2(glowTexelAcross.y, glowTexelDown.y))));
    }
    else if (Is(input.Style.x, DesaturateMode))
    {
        shaded.rgb = dot(shaded.rgb, LuminanceWeights);
    }
    else if (Is(input.Style.x, TileOverlayMode))
    {
        shaded = TileOverlayAt(input.OverlayTile);
    }
    else if (Is(input.Style.x, SilhouetteMode))
    {
        shaded = input.Color * texel.a;
    }
    else if (Is(input.Style.x, BlurMode))
    {
        shaded = Blurred(input.TexCoord, input.SourceBounds, texelAcross, texelDown, input.Style.w) * input.Color;
    }
    else if (Is(input.Style.x, SoundWavesMode))
    {
        shaded = input.Color * SoundWavesAt(input.TexCoord, input.Style.w / SoundWavePhaseSteps);
    }
    else if (Is(input.Style.x, ShadowMode))
    {
        shaded = Is(input.Style.y, NoGlow) ? shaded : shaded * (1 - GlowAt(input.GlowTexel).a);
        return HasFlag(input.Style.z, LitByLightFlag) ? shaded * dot(LightAt(input.GlowTexel).rgb, LuminanceWeights) : shaded;
    }
    else if (input.Style.x > DesaturateMode + 0.5 && !Is(input.Style.x, SilhouetteMaskMode))
    {
        shaded *= FadeOf(input.TexCoord, texelAcross, texelDown, input.Style.x, input.Style.w);
    }

    if (!Is(input.Style.y, NoGlow) && !Is(input.Style.y, GlowLightOnlyAtGroundPoint))
    {
        shaded = Lit(shaded, GlowAt(input.GlowTexel));
    }

    if (HasFlag(input.Style.z, LitByLightFlag))
    {
        shaded = InLight(shaded, LightAt(input.GlowTexel));
    }

    return shaded;
}

technique Sprite
{
    pass Draw
    {
        VertexShader = compile vs_3_0 TransformSprite();
        PixelShader = compile ps_3_0 ShadeSprite();
    }
}
