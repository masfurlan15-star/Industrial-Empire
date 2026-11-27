using System;
using Godot;

namespace IndustrialEmpire.Game;

public enum CameraPreset
{
    Isometric = 0,
    PumpCloseup = 1,
    PanelAndGauges = 2,
    Overview = 3
}

/// <summary>
/// Adjustable isometric-style industrial orbit camera with smooth presets, WASD/MMB pan,
/// RMB orbit, scroll zoom, and deterministic benchmark sweep mode.
/// </summary>
public partial class PilotCameraController : Node3D
{
    public Camera3D Camera { get; private set; } = null!;

    private Vector3 _target = new(0.0f, 1.35f, 0.0f);
    private float _yawDeg = 36.0f;
    private float _pitchDeg = 32.0f;
    private float _distance = 13.8f;

    private Vector3 _desiredTarget = new(0.0f, 1.35f, 0.0f);
    private float _desiredYawDeg = 36.0f;
    private float _desiredPitchDeg = 32.0f;
    private float _desiredDistance = 13.8f;

    private bool _orbiting;
    private bool _panning;
    public bool BenchmarkSweepEnabled { get; set; }
    public bool BenchmarkStaticCamera { get; set; }
    public float MaxZoomDistance { get; set; } = 36.0f;
    public float PanBoundX { get; set; } = 14.0f;
    public float PanBoundZ { get; set; } = 12.0f;
    private Vector3 _sweepCenter = new(0.0f, 1.35f, 0.2f);
    private float _sweepBaseDistance = 13.8f;
    private float _sweepTime;

    public override void _Ready()
    {
        Camera = new Camera3D
        {
            Name = "PilotCamera3D",
            Fov = 36.0f, // Subtle telephoto isometric compression matching industrial city/factory sims
            Near = 0.15f,
            Far = 520.0f,
            Current = true
        };
        AddChild(Camera);
        ApplyTransformImmediate();
    }

    public void ConfigureBoundsForWorld(float spanX, float spanZ)
    {
        PanBoundX = Math.Max(14.0f, spanX * 0.60f);
        PanBoundZ = Math.Max(12.0f, spanZ * 0.60f);
        MaxZoomDistance = Math.Clamp(Math.Max(spanX, spanZ) * 1.45f, 32.0f, 240.0f);
    }

    public void ConfigureSweepAnchor(Vector3 center, float baseDistance)
    {
        _sweepCenter = center;
        _sweepBaseDistance = baseDistance;
        _sweepTime = 0.0f;
        SetCustomPose(center, 34.0f, 32.0f, baseDistance, immediate: true);
    }

    public void SetPreset(CameraPreset preset, bool immediate = false)
    {
        switch (preset)
        {
            case CameraPreset.Isometric:
                _desiredTarget = new Vector3(0.0f, 1.40f, 0.25f);
                _desiredYawDeg = 34.0f;
                _desiredPitchDeg = 31.0f;
                _desiredDistance = 14.2f;
                break;
            case CameraPreset.PumpCloseup:
                _desiredTarget = new Vector3(-0.35f, 1.05f, -0.55f);
                _desiredYawDeg = 28.0f;
                _desiredPitchDeg = 20.0f;
                _desiredDistance = 4.6f;
                break;
            case CameraPreset.PanelAndGauges:
                _desiredTarget = new Vector3(1.55f, 1.25f, 0.90f);
                _desiredYawDeg = 20.0f;
                _desiredPitchDeg = 18.0f;
                _desiredDistance = 5.8f;
                break;
            case CameraPreset.Overview:
                _desiredTarget = new Vector3(0.0f, 1.0f, -0.2f);
                _desiredYawDeg = -32.0f;
                _desiredPitchDeg = 42.0f;
                _desiredDistance = 19.5f;
                break;
        }

        if (immediate)
        {
            _target = _desiredTarget;
            _yawDeg = _desiredYawDeg;
            _pitchDeg = _desiredPitchDeg;
            _distance = _desiredDistance;
            ApplyTransformImmediate();
        }
    }

    public void SetCustomPose(Vector3 target, float yawDeg, float pitchDeg, float distance, bool immediate = true)
    {
        _desiredTarget = target;
        _desiredYawDeg = yawDeg;
        _desiredPitchDeg = Math.Clamp(pitchDeg, 8.0f, 78.0f);
        _desiredDistance = Math.Clamp(distance, 2.0f, MaxZoomDistance);

        if (immediate)
        {
            _target = _desiredTarget;
            _yawDeg = _desiredYawDeg;
            _pitchDeg = _desiredPitchDeg;
            _distance = _desiredDistance;
            ApplyTransformImmediate();
        }
    }

    public void FocusOn(Vector3 point, float distance)
    {
        _desiredTarget = point;
        _desiredDistance = Math.Clamp(distance, 2.2f, MaxZoomDistance);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (BenchmarkSweepEnabled || BenchmarkStaticCamera)
        {
            return;
        }

        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                _orbiting = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.Middle)
            {
                _panning = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                _desiredDistance = Math.Clamp(_desiredDistance * 0.88f, 2.2f, MaxZoomDistance);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                _desiredDistance = Math.Clamp(_desiredDistance * 1.14f, 2.2f, MaxZoomDistance);
            }
        }
        else if (@event is InputEventMouseMotion mm)
        {
            if (_orbiting)
            {
                _desiredYawDeg -= mm.Relative.X * 0.28f;
                _desiredPitchDeg = Math.Clamp(_desiredPitchDeg + mm.Relative.Y * 0.24f, 10.0f, 74.0f);
            }
            else if (_panning)
            {
                PanCamera(-mm.Relative.X * 0.0014f * _distance, mm.Relative.Y * 0.0014f * _distance);
            }
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (BenchmarkStaticCamera)
        {
            return;
        }

        if (BenchmarkSweepEnabled)
        {
            _sweepTime += dt;
            _yawDeg = 34.0f + MathF.Sin(_sweepTime * 0.30f) * 38.0f;
            _pitchDeg = 32.0f + MathF.Cos(_sweepTime * 0.20f) * 9.0f;
            _distance = _sweepBaseDistance + MathF.Sin(_sweepTime * 0.26f) * (_sweepBaseDistance * 0.28f);
            _target = _sweepCenter;
            ApplyTransformImmediate();
            return;
        }

        // Smooth keyboard panning (WASD / Arrow keys)
        Vector2 move = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) move.Y -= 1.0f;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) move.Y += 1.0f;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) move.X -= 1.0f;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) move.X += 1.0f;
        if (move.LengthSquared() > 0.01f)
        {
            move = move.Normalized() * dt * (_distance * 0.70f);
            PanCamera(move.X, move.Y);
        }

        float smooth = 1.0f - MathF.Exp(-10.0f * dt);
        _target = _target.Lerp(_desiredTarget, smooth);
        _yawDeg = Mathf.Lerp(_yawDeg, _desiredYawDeg, smooth);
        _pitchDeg = Mathf.Lerp(_pitchDeg, _desiredPitchDeg, smooth);
        _distance = Mathf.Lerp(_distance, _desiredDistance, smooth);

        ApplyTransformImmediate();
    }

    private void PanCamera(float rightDelta, float forwardDelta)
    {
        float yawRad = Mathf.DegToRad(_yawDeg);
        Vector3 right = new(MathF.Cos(yawRad), 0.0f, -MathF.Sin(yawRad));
        Vector3 forward = new(MathF.Sin(yawRad), 0.0f, MathF.Cos(yawRad));
        _desiredTarget += right * rightDelta + forward * forwardDelta;
        _desiredTarget = new Vector3(
            Math.Clamp(_desiredTarget.X, -PanBoundX, PanBoundX),
            Math.Clamp(_desiredTarget.Y, 0.2f, 8.0f),
            Math.Clamp(_desiredTarget.Z, -PanBoundZ, PanBoundZ));
    }

    private void ApplyTransformImmediate()
    {
        float yawRad = Mathf.DegToRad(_yawDeg);
        float pitchRad = Mathf.DegToRad(_pitchDeg);

        float horiz = _distance * MathF.Cos(pitchRad);
        Vector3 offset = new(
            horiz * MathF.Sin(yawRad),
            _distance * MathF.Sin(pitchRad),
            horiz * MathF.Cos(yawRad));

        Camera.GlobalPosition = _target + offset;
        Camera.LookAt(_target, Vector3.Up);
    }
}
