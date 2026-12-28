using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Taking back the last step: first what is only half done, then what was built.</summary>
public partial class ToolController
{
    /// <summary>What would be undone is lit up on the map.</summary>
    public bool ShowsUndo { get; set; }
    /// <summary>What is lit up: which step of which city.</summary>
    private (SimWorld?, int) _litStep;

    /// <summary>The new line begins at a stop that stood there before: nothing has been built yet.</summary>
    private bool OnlyBegun => _linkFrom is not null && _linkFrom != _putDown;

    /// <summary>Whether something was begun that can be taken back a bit.</summary>
    public bool MidStep => _lineStops.Count > 0 || OnlyBegun;

    public void StepBack()
    {
        if (_main.Asking || _main.Covered || _main.Host.SkipProgress is not null) return;
        if (_held is not null) LetGo();
        // laid out by a finger, waiting for its yes
        else if (Draft.End is not null && !Draft.PansOnDrag) Draft.Clear();
        else if (_dragStart is not null) _dragStart = null;
        else if (_lineStops.Count > 1)
        {
            _lineStops.RemoveAt(_lineStops.Count - 1);
            PendingVersion++;
        }
        else if (_lineStops.Count == 1) ClearLine();
        else
        {
            var begun = OnlyBegun;
            _linkFrom = _putDown = _joined = null;
            SetLink(null);
            if (begun) return;
            if (Tool == Tool.Move) PutDown();
            _main.Host.Enqueue(new Undo());
        }
        _lastPreviewEnd = null;
    }

    private void LightUndo()
    {
        if (!ShowsUndo || MidStep)
        {
            _litStep = default;
            return;
        }
        List<Int2>? cells = null;
        _main.Host.ReadLocked(w =>
        {
            if (_litStep == (w, w.UndoVersion) && Spot is not null) return;
            _litStep = (w, w.UndoVersion);
            cells = [.. (w.UndoCells ?? []).Select(Grid.FromIndex)];
        });
        if (cells is not null) LightUp(cells);
    }

    /// <summary>Has these cells glow, and nothing else.</summary>
    private void LightUp(IReadOnlyCollection<Int2> cells)
    {
        System.Array.Clear(_spotCells);
        Spot = null;
        if (cells.Count == 0) return;
        foreach (var c in cells) _spotCells[Grid.Index(c)] = 255;
        _spotMap.Update(Image.CreateFromData(Grid.Size, Grid.Size, false, Image.Format.R8, _spotCells));
        int x0 = cells.Min(c => c.X), y0 = cells.Min(c => c.Y), x1 = cells.Max(c => c.X), y1 = cells.Max(c => c.Y);
        Spot = new Rect2(x0 * Grid.CellMeters, y0 * Grid.CellMeters, (x1 - x0 + 1) * Grid.CellMeters, (y1 - y0 + 1) * Grid.CellMeters);
    }
}
