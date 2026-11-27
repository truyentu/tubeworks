using System;
using System.Windows.Forms;
using Macad.Occt;

namespace Tube.Gui
{
    /// <summary>
    /// OCCT 3D Viewer wrapper for WPF WindowsFormsHost
    /// </summary>
    public sealed class OccViewer : IDisposable
    {
        private readonly Panel panel;
        private V3d_View? view;
        private AIS_InteractiveContext? context;
        private bool disposed;
        private bool wireframeMode;

        public Control Control => panel;

        public OccViewer()
        {
            panel = new Panel { Dock = DockStyle.Fill, BackColor = System.Drawing.Color.FromArgb(10, 13, 18) };
            panel.Paint += OnPaint;
            panel.Resize += OnResize;
            panel.MouseDown += OnMouseDown;
            panel.MouseMove += OnMouseMove;
            panel.MouseWheel += OnMouseWheel;

            InitializeViewer();
        }

        private void InitializeViewer()
        {
            try
            {
                // Create viewer
                var viewer = new V3d_Viewer();
                view = viewer.CreateView();
                view.SetWindow(new WNT_Window(panel.Handle));

                // Create interactive context
                context = new AIS_InteractiveContext(viewer);

                // Configure view
                view.SetBackgroundColor(Quantity_Color.FromHex(0x0A0D12));
                view.TriedronDisplay(Aspect_TypeOfTriedronPosition.Aspect_TOTP_LEFT_LOWER,
                                     Quantity_Color.FromHex(0x6B7280), 0.08);
                view.SetShadingModel(V3d_TypeOfShadingModel.V3d_PHONG);

                // Lighting
                view.SetLightOn();

                panel.Invalidate();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Failed to initialize OCCT viewer: {ex.Message}", ex);
            }
        }

        public void LoadStep(string stepFilePath)
        {
            if (context == null || view == null)
                throw new InvalidOperationException("Viewer not initialized");

            try
            {
                // Clear existing shapes
                context.RemoveAll(true);

                // Import STEP
                using var reader = new STEPControl_Reader();
                var status = reader.ReadFile(stepFilePath);
                if (status != IFSelect_ReturnStatus.IFSelect_RetDone)
                    throw new InvalidOperationException($"Failed to read STEP file: {status}");

                reader.TransferRoots();
                var shape = reader.OneShape();

                // Display shape
                var aisShape = new AIS_Shape(shape);
                aisShape.SetColor(Quantity_Color.FromHex(0x38BDF8));
                aisShape.SetTransparency(0.0);

                context.Display(aisShape, true);
                context.SetDisplayMode(aisShape, 1, true); // Shaded mode

                FitAll();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Failed to load STEP geometry: {ex.Message}", ex);
            }
        }

        public void FitAll()
        {
            view?.FitAll(0.01, false);
            view?.ZFitAll();
            panel.Invalidate();
        }

        public void ToggleWireframe()
        {
            if (context == null) return;

            wireframeMode = !wireframeMode;
            int displayMode = wireframeMode ? 0 : 1; // 0=wireframe, 1=shaded

            var objects = context.DisplayedObjects();
            foreach (var obj in objects)
            {
                if (obj is AIS_Shape aisShape)
                {
                    context.SetDisplayMode(aisShape, displayMode, true);
                }
            }
            context.UpdateCurrentViewer();
            panel.Invalidate();
        }

        private void OnPaint(object? sender, PaintEventArgs e)
        {
            view?.Redraw();
        }

        private void OnResize(object? sender, EventArgs e)
        {
            if (view != null && panel.Width > 0 && panel.Height > 0)
            {
                view.MustBeResized();
                panel.Invalidate();
            }
        }

        private System.Drawing.Point lastMousePos;
        private bool isRotating;
        private bool isPanning;

        private void OnMouseDown(object? sender, MouseEventArgs e)
        {
            lastMousePos = e.Location;

            if (e.Button == MouseButtons.Left)
                isRotating = true;
            else if (e.Button == MouseButtons.Middle)
                isPanning = true;
        }

        private void OnMouseMove(object? sender, MouseEventArgs e)
        {
            if (view == null) return;

            int dx = e.X - lastMousePos.X;
            int dy = e.Y - lastMousePos.Y;

            if (isRotating)
            {
                view.Rotation(dx, dy);
                panel.Invalidate();
            }
            else if (isPanning)
            {
                view.Pan(dx, dy);
                panel.Invalidate();
            }

            lastMousePos = e.Location;

            if (e.Button == MouseButtons.None)
            {
                isRotating = false;
                isPanning = false;
            }
        }

        private void OnMouseWheel(object? sender, MouseEventArgs e)
        {
            if (view == null) return;

            double factor = e.Delta > 0 ? 1.1 : 0.9;
            view.SetZoom(factor, true);
            panel.Invalidate();
        }

        public void Dispose()
        {
            if (disposed) return;

            context?.RemoveAll(false);
            view?.Remove();

            view = null;
            context = null;
            disposed = true;
        }
    }
}
