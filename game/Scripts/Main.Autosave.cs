using System;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The game saves by itself at midnight and before the city is left; <see cref="AutosavePlan"/> says when, <see cref="SaveSlots"/> how many are kept.</summary>
public partial class Main
{
    private AutosavePlan _autosave = new();
    /// <summary>Off while the game is driven from the command line: that must not touch the player's saves.</summary>
    private bool _autosaves;
    /// <summary>A city is being played, not only waiting behind the start screen.</summary>
    private bool _playing;
    private bool _leaving, _quitting;
    /// <summary>The autosave being written.</summary>
    private Task _keeping = Task.CompletedTask;

    /// <summary>Of the picture that goes with a save: the start screen shows the newest one large.</summary>
    private const int PictureWidth = 640;

    private static double Now => Time.GetTicksMsec() / 1000.0;

    /// <summary>Whether leaving the city saves it first.</summary>
    public bool KeepsCity => _autosaves && _playing && !_data.Bankrupt;

    /// <summary>Another city took the place of the last one.</summary>
    private void BeginAutosaves(bool bare)
    {
        _playing = true;
        Host.ReadLocked(w => _autosave.Begin(w.Clock.Tick, Host.Orders, Now, bare));
    }

    private void AutosaveAtMidnight(long tick)
    {
        // the plan is asked even if nothing is to be saved, so that it knows which day it is
        if (_playing && _autosave.Midnight(tick, Host.Orders, Now) && KeepsCity) _ = Keep();
    }

    /// <summary>Whether the city would be lost, all or in part, if it were left now.</summary>
    private bool AtRisk()
    {
        var due = false;
        if (KeepsCity) Host.ReadLocked(w => due = _autosave.Leaving(w.Clock.Tick, Host.Orders));
        return due;
    }

    /// <summary>Returns at once when there is nothing to save.</summary>
    private Task KeepBeforeLeaving() => AtRisk() ? Keep() : Task.CompletedTask;

    /// <summary>Takes the city as it is now and writes it in the background; it holds still only while it is taken.</summary>
    private async Task Keep()
    {
        try
        {
            Hold(await Picture());
        }
        catch (Exception e)
        {
            GD.PushError($"autosave failed: {e.Message}");
        }
    }

    private void Hold(byte[]? picture)
    {
        SaveSlots.Snapshot? city = null;
        Host.ReadLocked(w =>
        {
            if (w.Budget.Bankrupt) return;
            city = new(w);
            _autosave.Saved(w.Clock.Tick, Host.Orders);
        });
        if (city is null) return;
        var (at, saves) = (Web.Now, Saves);
        void Write()
        {
            try { saves.AddAuto(city, at, picture); }
            catch (Exception e) { GD.PushError($"autosave failed: {e.Message}"); }
        }
        if (Web.On)
        {
            Write();
            Web.KeepFiles();
        }
        else _keeping = _keeping.ContinueWith(_ => Write(), TaskScheduler.Default);
    }

    /// <summary>The city from where the player looks at it, drawn aside: the panels stay on the screen. Null when nothing is drawn, as in a minimised window.</summary>
    private async Task<byte[]?> Picture()
    {
        if (!DisplayServer.WindowCanDraw()) return null;
        var size = GetViewport().GetVisibleRect().Size;
        var eye = Rig.Camera;
        var aside = new SubViewport
        {
            Size = new Vector2I(PictureWidth, Math.Max(1, (int)(PictureWidth * size.Y / size.X))),
            World3D = GetViewport().FindWorld3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
        };
        var cam = new Camera3D { Fov = eye.Fov, Near = eye.Near, Far = eye.Far, KeepAspect = eye.KeepAspect, Attributes = eye.Attributes };
        aside.AddChild(cam);
        AddChild(aside);
        cam.GlobalTransform = eye.GlobalTransform;
        cam.MakeCurrent();
        // the first of these frames may have begun already
        for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var img = aside.GetTexture().GetImage();
        aside.QueueFree();
        return img is null || img.IsEmpty() ? null : img.SavePngToBuffer();
    }

    /// <summary>Goes on to another city once this one is saved; asked again meanwhile, it does nothing.</summary>
    private async Task Leave(Action then)
    {
        if (_leaving) return;
        _leaving = true;
        try
        {
            await KeepBeforeLeaving();
            then();
        }
        finally
        {
            _leaving = false;
        }
    }

    /// <summary>The window is closed: the city is saved, and written to the end, before the game goes.</summary>
    private async void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        await KeepBeforeLeaving();
        await _keeping;
        Host.Stop();
        GetTree().Quit();
    }

    /// <summary>The game went to the background, from where a phone may end it without a word: there is no time for a picture.</summary>
    private void PutAside()
    {
        if (TouchMode.On)
        {
            _touch?.Reset();
            Host.StopSkip();
            // among the saves it stands still already, and knows how fast it went before
            if (_playing && !_hud.Covered) SetSpeed(GameSpeed.Paused);
        }
        try
        {
            if (AtRisk()) Hold(null);
            _keeping.Wait();
        }
        catch (Exception e)
        {
            GD.PushError($"autosave failed: {e.Message}");
        }
    }
}
