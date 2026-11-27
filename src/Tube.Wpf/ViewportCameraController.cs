using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Media3D;

namespace Tube.Wpf
{
    public enum ViewportNavigationMode
    {
        None = 0,
        Orbit = 1,
        Pan = 2,
        Zoom = 3,
        Roll = 4
    }

    public enum StandardViewKind
    {
        Front = 1,
        Back = 2,
        Left = 3,
        Right = 4,
        Top = 5,
        Bottom = 6,
        Isometric = 7
    }

    /// <summary>
    /// Pure-managed SOLIDWORKS-inspired 3D camera controller maintaining a proper
    /// right-handed orthonormal camera frame (det([Right, Up, -Forward]) == +1).
    /// Note: WPF PerspectiveCamera.FieldOfView is a HORIZONTAL angle in degrees.
    /// </summary>
    public sealed class ViewportCameraController
    {
        private const double MinDistanceMm = 2.0;
        private const double MaxDistanceMm = 250000.0;
        private const double WheelStepRatio = 1.15;
        private const double OrbitDegreesPerPixel = 0.38;

        private Point3D _position;
        private Point3D _target = new Point3D(0, 0, 0);
        private Vector3D _forward = new Vector3D(-1, 1, -0.5);
        private Vector3D _up = new Vector3D(0, 0, 1);
        private Vector3D _right = new Vector3D(1, 1, 0);
        private double _distance = 500.0;
        private double _fieldOfViewDegrees = 42.0;

        public Point3D Position => _position;
        public Point3D Target => _target;
        public Vector3D Forward => _forward;
        public Vector3D Up => _up;
        public Vector3D Right => _right;
        public double Distance => _distance;

        public double FieldOfViewDegrees
        {
            get => _fieldOfViewDegrees;
            set
            {
                if (double.IsNaN(value) || double.IsInfinity(value)) return;
                _fieldOfViewDegrees = Math.Max(10.0, Math.Min(120.0, value));
            }
        }

        /// <summary>
        /// False by default to match SOLIDWORKS factory behavior:
        /// pushing scroll wheel away (Delta &gt; 0) zooms OUT; pulling toward user (Delta &lt; 0) zooms IN.
        /// Set true to invert ("Reverse mouse wheel zoom direction").
        /// </summary>
        public bool ReverseWheelZoom { get; set; }

        public Point3D BoundsCenter { get; private set; } = new Point3D(0, 0, 0);
        public double BoundsRadius { get; private set; } = 100.0;
        public Point3D ActivePivot { get; private set; } = new Point3D(0, 0, 0);
        public bool HasExplicitHitPivot { get; private set; }

        public ViewportCameraController()
        {
            SetOrbitDegrees(-180.0 / 3.2, 180.0 / 7.5);
        }

        public static ViewportNavigationMode ResolveMiddleDragMode(ModifierKeys modifiers)
        {
            if ((modifiers & ModifierKeys.Control) != 0)
                return ViewportNavigationMode.Pan;
            if ((modifiers & ModifierKeys.Shift) != 0)
                return ViewportNavigationMode.Zoom;
            if ((modifiers & ModifierKeys.Alt) != 0)
                return ViewportNavigationMode.Roll;
            return ViewportNavigationMode.Orbit;
        }

        public void SetBounds(Point3D min, Point3D max)
        {
            BoundsCenter = new Point3D(
                0.5 * (min.X + max.X),
                0.5 * (min.Y + max.Y),
                0.5 * (min.Z + max.Z));
            double dx = max.X - min.X;
            double dy = max.Y - min.Y;
            double dz = max.Z - min.Z;
            double radius = 0.5 * Math.Sqrt(dx * dx + dy * dy + dz * dz);
            BoundsRadius = radius < 10.0 ? 50.0 : radius;
        }

        public void FitToBounds(
            Point3D min,
            Point3D max,
            bool resetOrientationToIsometric = true,
            double viewportWidth = 0.0,
            double viewportHeight = 0.0)
        {
            SetBounds(min, max);
            _target = BoundsCenter;
            double tanHalfX = Math.Tan((_fieldOfViewDegrees * 0.5) * Math.PI / 180.0);
            double effectiveTanHalf = tanHalfX;
            if (viewportWidth > 1.0 && viewportHeight > 1.0 && viewportHeight < viewportWidth)
            {
                effectiveTanHalf = Math.Max(0.05, tanHalfX * (viewportHeight / viewportWidth));
            }
            _distance = ClampDistance((BoundsRadius / effectiveTanHalf) * 1.35);

            if (resetOrientationToIsometric)
            {
                SetOrbitBasisRadians(-Math.PI / 3.2, Math.PI / 7.5);
            }
            else
            {
                OrthonormalizeBasis();
            }

            _position = _target - _forward * _distance;
            ActivePivot = BoundsCenter;
            HasExplicitHitPivot = false;
        }

        public void ZoomToFit(double viewportWidth = 0.0, double viewportHeight = 0.0)
        {
            _target = BoundsCenter;
            double tanHalfX = Math.Tan((_fieldOfViewDegrees * 0.5) * Math.PI / 180.0);
            double effectiveTanHalf = tanHalfX;
            if (viewportWidth > 1.0 && viewportHeight > 1.0 && viewportHeight < viewportWidth)
            {
                effectiveTanHalf = Math.Max(0.05, tanHalfX * (viewportHeight / viewportWidth));
            }

            _distance = ClampDistance((BoundsRadius / effectiveTanHalf) * 1.30);
            OrthonormalizeBasis();
            _position = _target - _forward * _distance;
            ActivePivot = BoundsCenter;
            HasExplicitHitPivot = false;
        }

        public void SetOrbitDegrees(double yawDegrees, double pitchDegrees)
        {
            double yawRad = yawDegrees * Math.PI / 180.0;
            double maxPitch = 88.5 * Math.PI / 180.0;
            double pitchRad = Math.Max(-maxPitch, Math.Min(maxPitch, pitchDegrees * Math.PI / 180.0));
            SetOrbitBasisRadians(yawRad, pitchRad);
            _position = _target - _forward * _distance;
        }

        public void SetStandardView(StandardViewKind view, double viewportWidth = 0.0, double viewportHeight = 0.0)
        {
            switch (view)
            {
                case StandardViewKind.Front:
                    // Looking from -Y toward +Y, +Z up, +X right
                    _forward = new Vector3D(0, 1, 0);
                    _up = new Vector3D(0, 0, 1);
                    break;
                case StandardViewKind.Back:
                    // Looking from +Y toward -Y, +Z up, -X right
                    _forward = new Vector3D(0, -1, 0);
                    _up = new Vector3D(0, 0, 1);
                    break;
                case StandardViewKind.Left:
                    // Looking from -X toward +X, +Z up, -Y right
                    _forward = new Vector3D(1, 0, 0);
                    _up = new Vector3D(0, 0, 1);
                    break;
                case StandardViewKind.Right:
                    // Looking from +X toward -X, +Z up, +Y right
                    _forward = new Vector3D(-1, 0, 0);
                    _up = new Vector3D(0, 0, 1);
                    break;
                case StandardViewKind.Top:
                    // Looking from +Z down toward -Z, +Y up, +X right
                    _forward = new Vector3D(0, 0, -1);
                    _up = new Vector3D(0, 1, 0);
                    break;
                case StandardViewKind.Bottom:
                    // Looking from -Z up toward +Z, -Y up, +X right
                    _forward = new Vector3D(0, 0, 1);
                    _up = new Vector3D(0, -1, 0);
                    break;
                default:
                    SetOrbitBasisRadians(-Math.PI / 3.2, Math.PI / 7.5);
                    break;
            }

            OrthonormalizeBasis();
            ZoomToFit(viewportWidth, viewportHeight);
        }

        public Point ProjectToScreen(Point3D worldPoint, double viewportWidth, double viewportHeight)
        {
            double w = Math.Max(1.0, viewportWidth);
            double h = Math.Max(1.0, viewportHeight);
            var rel = worldPoint - _position;
            double depth = Vector3D.DotProduct(rel, _forward);
            if (Math.Abs(depth) < 1e-9)
                depth = depth >= 0 ? 1e-9 : -1e-9;

            double tanHalfX = Math.Tan((_fieldOfViewDegrees * 0.5) * Math.PI / 180.0);
            double tanHalfY = tanHalfX * (h / w);

            double ndcX = Vector3D.DotProduct(rel, _right) / (depth * tanHalfX);
            double ndcY = Vector3D.DotProduct(rel, _up) / (depth * tanHalfY);

            double sx = 0.5 * w * (1.0 + ndcX);
            double sy = 0.5 * h * (1.0 - ndcY);
            return new Point(sx, sy);
        }

        public Point3D UnprojectAtDepth(Point screenPoint, double viewportWidth, double viewportHeight, double depthAlongForward)
        {
            double w = Math.Max(1.0, viewportWidth);
            double h = Math.Max(1.0, viewportHeight);
            double depth = Math.Max(0.1, depthAlongForward);

            double tanHalfX = Math.Tan((_fieldOfViewDegrees * 0.5) * Math.PI / 180.0);
            double tanHalfY = tanHalfX * (h / w);

            double ndcX = (2.0 * screenPoint.X / w) - 1.0;
            double ndcY = 1.0 - (2.0 * screenPoint.Y / h);

            return _position
                + _forward * depth
                + _right * (ndcX * depth * tanHalfX)
                + _up * (ndcY * depth * tanHalfY);
        }

        public void BeginPivot(Point3D? raycastHitPoint, double viewportWidth, double viewportHeight)
        {
            if (raycastHitPoint.HasValue)
            {
                double hitDepth = Vector3D.DotProduct(raycastHitPoint.Value - _position, _forward);
                if (hitDepth > 0.05)
                {
                    ActivePivot = raycastHitPoint.Value;
                    HasExplicitHitPivot = true;
                    return;
                }
            }

            HasExplicitHitPivot = false;
            if (IsPointVisibleOnScreen(BoundsCenter, viewportWidth, viewportHeight))
            {
                ActivePivot = BoundsCenter;
            }
            else
            {
                ActivePivot = _target;
            }
        }

        public void ClearExplicitPivot()
        {
            HasExplicitHitPivot = false;
        }

        public void Orbit(double deltaPixelsX, double deltaPixelsY)
        {
            if (Math.Abs(deltaPixelsX) <= 1e-12 && Math.Abs(deltaPixelsY) <= 1e-12)
                return;

            var posOffset = _position - ActivePivot;
            var tgtOffset = _target - ActivePivot;

            if (Math.Abs(deltaPixelsX) > 1e-12)
            {
                var qYaw = new Quaternion(_up, -deltaPixelsX * OrbitDegreesPerPixel);
                var mYaw = Matrix3D.Identity;
                mYaw.Rotate(qYaw);
                posOffset = mYaw.Transform(posOffset);
                tgtOffset = mYaw.Transform(tgtOffset);
                _forward = mYaw.Transform(_forward);
                _up = mYaw.Transform(_up);
                OrthonormalizeBasis();
            }

            if (Math.Abs(deltaPixelsY) > 1e-12)
            {
                var qPitch = new Quaternion(_right, -deltaPixelsY * OrbitDegreesPerPixel);
                var mPitch = Matrix3D.Identity;
                mPitch.Rotate(qPitch);
                posOffset = mPitch.Transform(posOffset);
                tgtOffset = mPitch.Transform(tgtOffset);
                _forward = mPitch.Transform(_forward);
                _up = mPitch.Transform(_up);
                OrthonormalizeBasis();
            }

            _position = ActivePivot + posOffset;
            _target = _position + _forward * _distance;
        }

        public void Roll(double deltaPixelsX, double deltaPixelsY, Point currentMouse, double viewportWidth, double viewportHeight)
        {
            if (Math.Abs(deltaPixelsX) <= 1e-12 && Math.Abs(deltaPixelsY) <= 1e-12)
                return;

            double cx = 0.5 * Math.Max(1.0, viewportWidth);
            double cy = 0.5 * Math.Max(1.0, viewportHeight);
            var prevMouse = new Point(currentMouse.X - deltaPixelsX, currentMouse.Y - deltaPixelsY);

            double vx0 = prevMouse.X - cx;
            double vy0 = prevMouse.Y - cy;
            double vx1 = currentMouse.X - cx;
            double vy1 = currentMouse.Y - cy;

            double rollDeg;
            if ((vx0 * vx0 + vy0 * vy0) >= 576.0 && (vx1 * vx1 + vy1 * vy1) >= 576.0)
            {
                double a0 = Math.Atan2(vy0, vx0);
                double a1 = Math.Atan2(vy1, vx1);
                double dRad = a1 - a0;
                while (dRad > Math.PI) dRad -= 2.0 * Math.PI;
                while (dRad < -Math.PI) dRad += 2.0 * Math.PI;
                rollDeg = -dRad * (180.0 / Math.PI);
            }
            else
            {
                rollDeg = -deltaPixelsX * 0.35;
            }

            if (Math.Abs(rollDeg) <= 1e-12)
                return;

            var qRoll = new Quaternion(_forward, rollDeg);
            var mRoll = Matrix3D.Identity;
            mRoll.Rotate(qRoll);

            _position = ActivePivot + mRoll.Transform(_position - ActivePivot);
            _up = mRoll.Transform(_up);
            OrthonormalizeBasis();
            _target = _position + _forward * _distance;
        }

        public void PanByPixels(double deltaPixelsX, double deltaPixelsY, double viewportWidth, double viewportHeight)
        {
            if (Math.Abs(deltaPixelsX) <= 1e-12 && Math.Abs(deltaPixelsY) <= 1e-12)
                return;

            double w = Math.Max(1.0, viewportWidth);
            double pivotDepth = Vector3D.DotProduct(ActivePivot - _position, _forward);
            double refDepth = pivotDepth > 0.2 ? pivotDepth : _distance;

            double tanHalfX = Math.Tan((_fieldOfViewDegrees * 0.5) * Math.PI / 180.0);
            double mmPerPixel = (2.0 * refDepth * tanHalfX) / w;

            var worldDelta = (-deltaPixelsX * _right + deltaPixelsY * _up) * mmPerPixel;
            _position += worldDelta;
            _target += worldDelta;
            ActivePivot += worldDelta;
        }

        public void ZoomAtScreenPoint(
            int wheelDelta,
            Point cursor,
            double viewportWidth,
            double viewportHeight,
            Point3D? raycastHitPoint = null)
        {
            if (wheelDelta == 0)
                return;

            Point3D anchor;
            if (raycastHitPoint.HasValue && Vector3D.DotProduct(raycastHitPoint.Value - _position, _forward) > 0.1)
            {
                anchor = raycastHitPoint.Value;
            }
            else
            {
                anchor = UnprojectAtDepth(cursor, viewportWidth, viewportHeight, _distance);
            }

            double notches = wheelDelta / 120.0;
            double exponent = ReverseWheelZoom ? -notches : notches;
            double rawFactor = Math.Pow(WheelStepRatio, exponent);
            ApplyZoomAroundAnchor(rawFactor, anchor);
        }

        public void ZoomContinuous(double deltaPixelsY, Point3D anchor)
        {
            if (Math.Abs(deltaPixelsY) <= 1e-12)
                return;
            double rawFactor = Math.Exp(deltaPixelsY * 0.0055);
            ApplyZoomAroundAnchor(rawFactor, anchor);
        }

        public void ApplyTo(PerspectiveCamera camera)
        {
            if (camera == null) return;
            camera.FieldOfView = _fieldOfViewDegrees;
            camera.Position = _position;
            camera.LookDirection = _forward * _distance;
            camera.UpDirection = _up;
            camera.NearPlaneDistance = Math.Max(0.05, _distance * 0.0015);
            camera.FarPlaneDistance = Math.Max(10000.0, _distance * 30.0);
        }

        private void ApplyZoomAroundAnchor(double rawFactor, Point3D anchor)
        {
            double newDistance = ClampDistance(_distance * rawFactor);
            double k = newDistance / _distance;
            _position = anchor + (_position - anchor) * k;
            _distance = newDistance;
            _target = _position + _forward * _distance;
        }

        private bool IsPointVisibleOnScreen(Point3D point, double viewportWidth, double viewportHeight)
        {
            if (viewportWidth <= 1.0 || viewportHeight <= 1.0)
                return true;
            double depth = Vector3D.DotProduct(point - _position, _forward);
            if (depth <= 0.1)
                return false;
            var p = ProjectToScreen(point, viewportWidth, viewportHeight);
            return p.X >= 0.0 && p.X <= viewportWidth && p.Y >= 0.0 && p.Y <= viewportHeight;
        }

        private void SetOrbitBasisRadians(double yawRad, double pitchRad)
        {
            double cosPitch = Math.Cos(pitchRad);
            double sinPitch = Math.Sin(pitchRad);
            double cosYaw = Math.Cos(yawRad);
            double sinYaw = Math.Sin(yawRad);

            var offsetUnit = new Vector3D(cosPitch * cosYaw, cosPitch * sinYaw, sinPitch);
            _forward = -offsetUnit;
            _right = new Vector3D(-sinYaw, cosYaw, 0.0);
            _up = Vector3D.CrossProduct(_right, _forward);
            OrthonormalizeBasis();
        }

        private void OrthonormalizeBasis()
        {
            if (_forward.LengthSquared < 1e-18)
                _forward = new Vector3D(0, 1, 0);
            _forward.Normalize();

            _right = Vector3D.CrossProduct(_forward, _up);
            if (_right.LengthSquared < 1e-18)
            {
                var fallbackUp = Math.Abs(_forward.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(0, 1, 0);
                _right = Vector3D.CrossProduct(_forward, fallbackUp);
            }
            _right.Normalize();

            _up = Vector3D.CrossProduct(_right, _forward);
            _up.Normalize();
        }

        private static double ClampDistance(double d) =>
            Math.Max(MinDistanceMm, Math.Min(MaxDistanceMm, d));
    }
}
