using System;
using System.Windows.Markup;
using AutoMute.Kern;

namespace AutoMute.Gui
{
    /// <summary>Übersetzter Text in XAML: Text="{local:T 'Deutscher Text'}". Ein \ im Text muss doppelt stehen.</summary>
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class TExtension : MarkupExtension
    {
        [ConstructorArgument("text")] public string Text { get; set; }
        public TExtension(string text) { Text = text; }
        public override object ProvideValue(IServiceProvider dienste) => Sprachen.T(Text);
    }
}
