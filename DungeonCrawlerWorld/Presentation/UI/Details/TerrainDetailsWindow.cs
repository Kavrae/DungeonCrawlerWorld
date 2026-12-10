using UIEngine.UI;
using Game.Terrain;
using UIEngine.Rendering;

namespace Presentation.UI.Details;

/// <summary>A terrain's details from its definition alone, built by TerrainDetailsContent a section at a time, as Aura Details hosts AuraDetailsContent.</summary>
/// <remarks>The host is WrapContent and tiles its children vertically; every row is built against the width Configure is given, in advanced mode.</remarks>
public sealed class TerrainDetailsWindow(
    ElementServices services,
    SpriteSheetService spriteSheetService,
    EffectTextNames names)
    : Window(services)
{
    private readonly TerrainDetailsContent _content = new(services, spriteSheetService, names);

    private bool _configured;
    private float _contentWidth;
    private bool _childrenReady;

    /// <summary>Shows definition with every row built to contentWidth -- safe before the first Initialize (the build waits for it) and after (rebuilds at once).</summary>
    public void Configure(TerrainDefinition definition, float contentWidth)
    {
        _content.Configure(definition);
        _configured = true;
        _contentWidth = contentWidth;

        if (_childrenReady)
        {
            Rebuild();
        }
    }

    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();
        _childrenReady = true;

        Rebuild();
    }

    private void Rebuild()
    {
        ElementPoolService.CloseAllChildren(this);

        if (!_configured)
        {
            return;
        }

        var width = _contentWidth - ContentPadding.X * 2;
        _content.Refresh();
        var column = new DetailsColumn(DetailsMode.Advanced, static stat => LineStyle.Of(stat), []);
        foreach (var section in DetailsSections.InOrder)
        {
            _content.Build(section, this, width, column);
        }
    }
}
