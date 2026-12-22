using System.Drawing;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Display;
using Rhino.Geometry;

namespace BetterGhPanel
{
    public sealed partial class BetterPanelComponent
    {
        private bool _watchingSelectedPreview;

        internal void WatchSelectedPreview(bool watch)
        {
            if (watch == _watchingSelectedPreview) return;
            _watchingSelectedPreview = watch;
            if (watch) DisplayPipeline.PreDrawTransparentObjects += DrawSelectedPreview;
            else DisplayPipeline.PreDrawTransparentObjects -= DrawSelectedPreview;
        }

        // GH_Document.PreviewDrawObjects skips unselected components in selected-only mode.
        private void DrawSelectedPreview(object? sender, DrawEventArgs e)
        {
            if (!_watchingSelectedPreview || Attributes.Selected || Hidden || Locked || !_highlight.HasVisiblePreview) return;
            var document = OnPingDocument();
            if (document == null || document.PreviewFilter != GH_PreviewFilter.Selected || document.PreviewMode == GH_PreviewMode.Disabled ||
                !document.Enabled || document != Instances.ActiveCanvas?.Document || !Equals(e.RhinoDoc, document.RhinoDocument) ||
                e.Viewport == null || e.Viewport.ViewportType != ViewportType.StandardModelingViewport && e.Viewport.ViewportType != ViewportType.DetailViewport ||
                document.PreviewBoundary?.IsVisible(this) == false ||
                !document.Properties.KeepOpen && Instances.DocumentEditor?.Visible != true && !Instances.IsRemotePanelVisible) return;

            var args = new SelectedPreviewArgs(document, e);
            DrawViewportWires(args);
            if (document.PreviewMode == GH_PreviewMode.Shaded) DrawViewportMeshes(args);
        }

        private sealed class SelectedPreviewArgs : IGH_PreviewArgs
        {
            internal SelectedPreviewArgs(GH_Document document, DrawEventArgs e)
            {
                Document = document;
                Display = e.Display;
                Viewport = e.Viewport;
                DefaultCurveThickness = Display.DefaultCurveThickness;
                WireColour = Color.FromArgb(255, document.PreviewColour);
                WireColour_Selected = Color.FromArgb(255, document.PreviewColourSelected);
                ShadeMaterial = GH_Material.CreateStandardMaterial(document.PreviewColour);
                ShadeMaterial_Selected = GH_Material.CreateStandardMaterial(document.PreviewColourSelected);
                MeshingParameters = document.PreviewCurrentMeshParameters();
            }

            public GH_Document Document { get; }
            public DisplayPipeline Display { get; }
            public RhinoViewport Viewport { get; }
            public int DefaultCurveThickness { get; }
            public Color WireColour { get; }
            public Color WireColour_Selected { get; }
            public DisplayMaterial ShadeMaterial { get; }
            public DisplayMaterial ShadeMaterial_Selected { get; }
            public MeshingParameters MeshingParameters { get; }
        }
    }
}
