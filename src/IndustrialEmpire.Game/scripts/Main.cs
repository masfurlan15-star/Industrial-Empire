using System;
using System.Globalization;
using System.Text;
using Godot;
using IndustrialEmpire.Application;

namespace IndustrialEmpire.Game;

/// <summary>
/// M0 Foundation entry scene proving Godot 4 .NET -> Application -> Pure .NET Core integration.
/// Supports both interactive placeholder inspection and deterministic headless smoke mode (-- --smoke).
/// </summary>
public partial class Main : Control
{
    private SimulationWorkspaceService _workspace = null!;
    private Label? _statusLabel;

    public override void _Ready()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        bool smokeMode = false;
        ulong seed = M0FixtureFactory.DefaultSeed;
        int ticks = 120;
        string? expectedDigest = null;

        for (int i = 0; i < userArgs.Length; i++)
        {
            switch (userArgs[i])
            {
                case "--smoke":
                    smokeMode = true;
                    break;
                case "--seed" when i + 1 < userArgs.Length:
                    seed = ulong.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    break;
                case "--ticks" when i + 1 < userArgs.Length:
                    ticks = int.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    break;
                case "--expected-digest" when i + 1 < userArgs.Length:
                    expectedDigest = userArgs[++i].Trim();
                    break;
            }
        }

        _workspace = SimulationWorkspaceService.CreateDefaultM0Workspace(seed);

        if (smokeMode)
        {
            RunHeadlessSmoke(ticks, expectedDigest);
            return;
        }

        BuildPlaceholderUi();
        RefreshStatusLabel();
    }

    private void RunHeadlessSmoke(int ticks, string? expectedDigest)
    {
        CommandResult result = _workspace.Execute(new StepSimulationCommand(ticks));
        if (!result.Succeeded)
        {
            GD.PrintErr($"GODOT_SMOKE_STATUS=FAIL");
            GD.PrintErr($"GODOT_SMOKE_ERROR={result.ErrorCode}: {result.Message}");
            GetTree().Quit(1);
            return;
        }

        SimulationSummaryDto summary = _workspace.GetSummary();
        GD.Print("Industrial Empire — Godot 4 .NET M0 Integration Smoke");
        GD.Print($"GODOT_SMOKE_ENGINE={Engine.GetVersionInfo()["string"]}");
        GD.Print($"GODOT_SMOKE_FIXTURE={summary.FixtureLabel}");
        GD.Print($"GODOT_SMOKE_SEED={summary.RootSeed}");
        GD.Print($"GODOT_SMOKE_TICK={summary.Tick}");
        GD.Print($"GODOT_SMOKE_INVARIANTS={summary.InvariantsValid}");
        GD.Print($"GODOT_SMOKE_DIGEST={summary.CanonicalDigest}");

        if (!summary.InvariantsValid)
        {
            GD.PrintErr("GODOT_SMOKE_STATUS=FAIL (Domain invariants invalid)");
            GetTree().Quit(1);
            return;
        }

        if (!string.IsNullOrWhiteSpace(expectedDigest) &&
            !string.Equals(summary.CanonicalDigest, expectedDigest, StringComparison.OrdinalIgnoreCase))
        {
            GD.PrintErr($"GODOT_SMOKE_STATUS=FAIL (Digest mismatch: expected={expectedDigest} actual={summary.CanonicalDigest})");
            GetTree().Quit(1);
            return;
        }

        GD.Print("GODOT_SMOKE_STATUS=PASS");
        GetTree().Quit(0);
    }

    private void BuildPlaceholderUi()
    {
        ColorRect background = new()
        {
            Color = new Color("#30363B"),
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        AddChild(background);

        MarginContainer margin = new()
        {
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        margin.AddThemeConstantOverride("margin_left", 32);
        margin.AddThemeConstantOverride("margin_top", 32);
        margin.AddThemeConstantOverride("margin_right", 32);
        margin.AddThemeConstantOverride("margin_bottom", 32);
        AddChild(margin);

        VBoxContainer stack = new();
        stack.AddThemeConstantOverride("separation", 16);
        margin.AddChild(stack);

        Label title = new()
        {
            Text = "INDUSTRIAL EMPIRE — M0 FOUNDATION PLACEHOLDER (NOT FINAL ART OR PHYSICS)"
        };
        title.AddThemeColorOverride("font_color", new Color("#DFDED5"));
        stack.AddChild(title);

        _statusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _statusLabel.AddThemeColorOverride("font_color", new Color("#B7B5AB"));
        stack.AddChild(_statusLabel);

        Button stepButton = new()
        {
            Text = "Step M0 Fixture +10 Ticks"
        };
        stepButton.Pressed += OnStepPressed;
        stack.AddChild(stepButton);
    }

    private void OnStepPressed()
    {
        _workspace.Execute(new StepSimulationCommand(10));
        RefreshStatusLabel();
    }

    private void RefreshStatusLabel()
    {
        if (_statusLabel is null)
        {
            return;
        }

        SimulationSummaryDto summary = _workspace.GetSummary();
        StringBuilder sb = new();
        sb.AppendLine($"Fixture: {summary.FixtureLabel}");
        sb.AppendLine($"Schema: {summary.SchemaVersion} | Seed: {summary.RootSeed} | Tick: {summary.Tick}");
        sb.AppendLine($"Invariants Valid: {summary.InvariantsValid} | Events: {summary.EventCount}");
        sb.AppendLine($"Canonical Digest: {summary.CanonicalDigest}");
        sb.AppendLine("Assets (M0 Placeholder Fixture):");
        foreach (AssetSummaryDto asset in summary.Assets)
        {
            sb.AppendLine($"  - {asset.Id} [{asset.Mode}] ticks={asset.RunningTicks} wear={asset.WearFraction:F4} volM3={asset.AccumulatedVolumeM3:F4}");
        }

        _statusLabel.Text = sb.ToString();
    }
}
