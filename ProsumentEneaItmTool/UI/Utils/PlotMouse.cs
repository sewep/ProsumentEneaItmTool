using System.Windows;
using System.Windows.Input;
using ScottPlot;
using ScottPlot.WPF;

namespace ProsumentEneaItmTool.UI.Utils
{
    internal static class PlotMouse
    {
        /// <summary>
        /// Position of the mouse in the chart coordinates. WPF gives it in device-independent units, ScottPlot uses pixels.
        /// </summary>
        public static Coordinates GetCoordinates(WpfPlot wpfPlot, MouseEventArgs e)
        {
            var position = e.GetPosition(wpfPlot);
            var source = PresentationSource.FromVisual(wpfPlot);
            var scaleX = source?.CompositionTarget.TransformToDevice.M11 ?? 1;
            var scaleY = source?.CompositionTarget.TransformToDevice.M22 ?? 1;

            return wpfPlot.Plot.GetCoordinates(new Pixel(position.X * scaleX, position.Y * scaleY));
        }
    }
}
