using Microsoft.UI.Xaml.Markup;

namespace Unplug.App;

/// <summary>Text in the current language: {local:T Key=action.save}. Pages are created again when the language changes.</summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class T : MarkupExtension
{
    public string Key { get; set; } = "";
    protected override object ProvideValue() => Loc.T(Key);
}
