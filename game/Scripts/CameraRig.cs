using Godot;

namespace OpenCity.Game;

/// <summary>Orbit camera: WASD/arrows pan, wheel zoom, right-drag rotate, middle-drag tilt, Q/E rotate.</summary>
public partial class CameraRig : Node3D
{
    public Camera3D Camera { get; private set; } = null!;
    public Vector3 Target = new(700, 0, 1920);
    private static readonly float HomeYaw = Mathf.DegToRad(-35), HomePitch = Mathf.DegToRad(48);
    public float Yaw = HomeYaw;
    public float Pitch = HomePitch;
    public float Distance = 520;
    /// <summary>Low enough to look at the street below an elevated road.</summary>
    private static readonly float MinPitch = Mathf.DegToRad(3);
    /// <summary>True while a right-drag rotated the view (so the release is not a "cancel" click).</summary>
    public bool RotatedThisDrag { get; private set; }

    /// <summary>The player cannot move the view, as before a city is chosen.</summary>
    public bool Locked;

    private Vector3 _target;
    private float _yaw, _pitch, _distance;
    private CameraAttributesPractical _attrs = null!;
    private float _dragAccum;

    public override void _Ready()
    {
        _attrs = new CameraAttributesPractical
        {
            DofBlurFarEnabled = true,
            DofBlurNearEnabled = true,
            DofBlurAmount = 0.11f,
        };
        Camera = new Camera3D { Far = 16000, Near = 1, Fov = 40, Attributes = _attrs };
        AddChild(Camera);
        Camera.MakeCurrent();
        _target = Target;
        _yaw = Yaw;
        _pitch = Pitch;
        _distance = Distance;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        // fingers come in by TouchInput; the mouse they pretend to be is for the buttons
        if (Locked || TouchMode.On) return;
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                ZoomBy(1 / 0.88f);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                ZoomBy(0.88f);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }:
                RotatedThisDrag = false;
                _dragAccum = 0;
                break;
            case InputEventMagnifyGesture mg:
                ZoomBy(mg.Factor);
                break;
            case InputEventPanGesture pg:
                Pan(pg.Delta.X * 0.02f * Settings.PanSensitivity, pg.Delta.Y * 0.02f * Settings.PanSensitivity);
                break;
            case InputEventMouseMotion mm when (mm.ButtonMask & MouseButtonMask.Right) != 0:
                TurnBy(-mm.Relative.X * 0.006f);
                TiltBy(mm.Relative.Y);
                _dragAccum += mm.Relative.Length();
                if (_dragAccum > 4) RotatedThisDrag = true;
                break;
            case InputEventMouseMotion mm when (mm.ButtonMask & MouseButtonMask.Middle) != 0:
                Pan(-mm.Relative.X * 0.0025f, -mm.Relative.Y * 0.0025f);
                break;
        }
    }

    private void Pan(float right, float forward)
    {
        var fwd = new Vector3(-Mathf.Sin(Yaw), 0, -Mathf.Cos(Yaw));
        var rgt = new Vector3(Mathf.Cos(Yaw), 0, -Mathf.Sin(Yaw));
        Target += (rgt * right + fwd * -forward) * Distance;
        KeepInside();
    }

    private void KeepInside()
    {
        Target.X = Mathf.Clamp(Target.X, -200, 4040);
        Target.Z = Mathf.Clamp(Target.Z, -200, 4040);
    }

    /// <summary>Moves the map along steadily, as the keys do: 1 to the right or away, -1 back.</summary>
    public void Drift(float right, float away, float seconds) => Pan(right * seconds * 0.9f, -away * seconds * 0.9f);

    /// <summary>Closer by this factor.</summary>
    public void ZoomBy(float factor) => Distance = Mathf.Clamp(Distance / factor, 40, 3200);

    public void TurnBy(float radians) => Yaw += radians;

    public void TiltBy(float pixels) => Pitch = Mathf.Clamp(Pitch + pixels * 0.004f, MinPitch, Mathf.DegToRad(86));

    /// <summary>The ground that was under one point of the screen comes to lie under the other.</summary>
    public void Slide(Vector2 from, Vector2 to)
    {
        if (GroundHit(from) is { } a && GroundHit(to) is { } b && a.DistanceTo(b) <= Distance)
        {
            Target += a - b;
            KeepInside();
        }
        else Pan((from.X - to.X) * 0.0025f, (from.Y - to.Y) * 0.0025f);
    }

    /// <summary>A finger has hold of the map: it slides along under it at once.</summary>
    public void Hold(Vector2 from, Vector2 to)
    {
        Slide(from, to);
        Snap();
    }

    /// <summary>The map let go of in motion: where the finger left it and how fast it went, in pixels a second.</summary>
    private (Vector2 At, Vector2 Speed) _glide;
    /// <summary>How soon it comes to rest: it goes on for a twelfth of what it would cover in a second.</summary>
    private const float Drag = 12;

    public void Glide(Vector2 at, Vector2 speed) => _glide = (at, speed);

    public void Stop() => _glide = default;

    /// <summary>There at once, without gliding.</summary>
    internal void Snap() => (_target, _yaw, _pitch, _distance) = (Target, Yaw, Pitch, Distance);

    public bool IsLevel => Mathf.Abs(Pitch - HomePitch) < 0.01f && Mathf.Abs(Mathf.AngleDifference(Yaw, HomeYaw)) < 0.01f;

    /// <summary>Back to the tilt and direction a city is first seen from, by the shorter way round.</summary>
    public void Level()
    {
        Yaw = HomeYaw + Mathf.Round((Yaw - HomeYaw) / Mathf.Tau) * Mathf.Tau;
        Pitch = HomePitch;
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        if (!Locked) Keys(dt);
        if (_glide.Speed.Length() > 20)
        {
            Hold(_glide.At, _glide.At + _glide.Speed * ((1 - Mathf.Exp(-dt * Drag)) / Drag));
            _glide.Speed *= Mathf.Exp(-dt * Drag);
        }

        var k = 1 - Mathf.Exp(-dt * 10);
        _target = _target.Lerp(Target, k);
        _yaw = Mathf.Lerp(_yaw, Yaw, k);
        _pitch = Mathf.Lerp(_pitch, Pitch, k);
        _distance = Mathf.Lerp(_distance, Distance, k);

        var dir = new Vector3(Mathf.Sin(_yaw) * Mathf.Cos(_pitch), Mathf.Sin(_pitch), Mathf.Cos(_yaw) * Mathf.Cos(_pitch));
        var pos = _target + dir * _distance;
        Camera.GlobalTransform = new Transform3D(Basis.Identity, pos).LookingAt(_target, Vector3.Up);

        // miniature look: sharp at the focus, soft before and beyond it
        _attrs.DofBlurFarDistance = _distance * 1.12f;
        _attrs.DofBlurFarTransition = _distance * 0.9f;
        _attrs.DofBlurNearDistance = _distance * 0.62f;
        _attrs.DofBlurNearTransition = _distance * 0.38f;
    }

    private void Keys(float dt)
    {
        float px = 0, pz = 0;
        if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) pz += 1;
        if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) pz -= 1;
        if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) px += 1;
        if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) px -= 1;
        if (Input.IsPhysicalKeyPressed(Key.Q)) Yaw += dt * 1.4f;
        if (Input.IsPhysicalKeyPressed(Key.E)) Yaw -= dt * 1.4f;
        if (px != 0 || pz != 0) Pan(px * dt * 0.9f, -pz * dt * 0.9f);
    }

    /// <summary>Mouse ray hit on the ground plane (y = 0).</summary>
    public Vector3? GroundHit(Vector2 screen, float height = 0)
    {
        var o = Camera.ProjectRayOrigin(screen);
        var d = Camera.ProjectRayNormal(screen);
        if (Mathf.Abs(d.Y) < 1e-4f) return null;
        var t = (height - o.Y) / d.Y;
        return t < 0 ? null : o + d * t;
    }
}
