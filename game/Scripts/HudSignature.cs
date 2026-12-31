using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The choice between the two landmarks: a button on the toolbar from the second milestone until one of them stands.</summary>
public partial class Hud
{
    private static readonly Color SignatureTint = new(1f, 0.84f, 0.45f);
    private Button _signature = null!;
    private readonly Dictionary<BuildingKind, Label> _signatureBest = [];

    /// <summary>What sets one of them apart on its card: the ground it takes, and what it could bring at the best place there is.</summary>
    private static void SignatureLine(Control col, string icon, Color tint, out Label text)
    {
        var line = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 4);
        col.AddChild(line);
        NewIcon(line, icon, 16, tint);
        text = NewLabel(line, 15);
    }

    /// <summary>For the automated tour.</summary>
    internal bool SignatureShown => _signature.Visible;

    private void SignatureCard(Control col, BuildingKind kind, Control before)
    {
        // two lines more than other cards have
        ((Control)col.GetParent()).CustomMinimumSize += new Vector2(0, 42);
        var size = Specs.Size(kind);
        var ground = NewLabel(col, 12, new Color(0.72f, 0.76f, 0.82f));
        ground.HorizontalAlignment = HorizontalAlignment.Center;
        ground.Text = $"{size}×{size}";
        col.MoveChild(ground, before.GetIndex());
        SignatureLine(col, kind == BuildingKind.CentralPark ? "levelUp" : "people", Palette.Good.Lightened(0.15f), out var best);
        col.MoveChild(best.GetParent(), before.GetIndex());
        _signatureBest[kind] = best;
        Localized(() => best.Text = "—");
    }

    private void CountSignatures()
    {
        if (!TrayOpen) return;
        int homes = 0, guests = 0;
        _main.Host.ReadLocked(w => (homes, guests) = (w.MostLiftedByPark(), w.MostFairVisitors()));
        _signatureBest[BuildingKind.CentralPark].Text = string.Format(L10n.T("signature.homes"), Fmt(homes));
        _signatureBest[BuildingKind.ConventionCenter].Text = string.Format(L10n.T("signature.guests"), Fmt(guests));
    }

    private void RefreshSignature(HudData d)
    {
        // the banner speaks first
        var open = d.MayChooseSignature && !d.Bankrupt && _goalTold < 0;
        if (_signature.Visible == open) return;
        _signature.Visible = open;
        if (open) return;
        // built, or another city has been loaded: nothing is left in hand of it
        if (_main.Tools.Tool is Tool.CentralPark or Tool.ConventionCenter) _main.Tools.SetTool(Tool.Inspect);
        else if (_flyouts.Exists(f => f.button == _signature && f.panel.Visible)) _main.Tools.PutAway();
    }

    /// <summary>What the landmark in hand would bring where it is held; null without one.</summary>
    private static string? SignatureWord(ToolController tools)
    {
        if (tools.PreviewLifted is { } homes) return string.Format(L10n.T("signature.lifts"), homes);
        if (tools.PreviewMinutes is not { } minutes) return null;
        return float.IsFinite(minutes) ? string.Format(L10n.T("signature.draws"), Mathf.RoundToInt(minutes), Fmt(SimWorld.FairVisitors(minutes))) : L10n.T("signature.noWay");
    }
}
