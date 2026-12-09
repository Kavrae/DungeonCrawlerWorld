using UIEngine.UI;
using Game.Modules.Auras;

namespace Presentation.UI.Details;

/// <summary>An aura's details from its definition alone, built by AuraDetailsContent a section at a time, as Action Details hosts ActionDetailsContent.</summary>
/// <remarks>The host is WrapContent and tiles its children vertically; every row is built against the width Configure is given, in advanced mode.</remarks>
public sealed class AuraDetailsWindow(
    ElementServices services,
    EffectTextNames names)
    : Window(services)
{
    private readonly AuraDetailsContent _content = new(services, names);

    private bool _configured;
    private float _contentWidth;
    private bool _childrenReady;

    /// <summary>Shows definition with every row built to contentWidth -- safe before the first Initialize (the build waits for it) and after (rebuilds at once).</summary>
    public void Configure(AuraDefinition definition, float contentWidth)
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
