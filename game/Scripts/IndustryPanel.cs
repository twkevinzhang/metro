using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How one kind of industry is doing, read under the sim lock.</summary>
public struct IndustryFigures
{
    public const int MarketDays = 30;

    public int Jobs, Staff;
    public IndustryBlock Block;
    /// <summary>How much firms want to come, -1..1.</summary>
    public float Demand;
    public float Commute, Freight;
    /// <summary>The kind's market over the last days, oldest first, today last (0.6..1).</summary>
    public float[] Market;

    public static void Read(SimWorld w, IndustryFigures[] into)
    {
        foreach (var k in IndustrySpecs.All)
        {
            ref var f = ref into[(int)k];
            f.Jobs = f.Staff = 0;
            f.Block = w.KindBlock(k);
            f.Demand = w.IndustryDemand(k);
            f.Commute = w.CommuteMinutes(k);
            f.Freight = w.FreightRatio(k);
            f.Market ??= new float[MarketDays];
            for (var d = 0; d < MarketDays; d++) f.Market[d] = w.Market(k, w.Clock.Day - MarketDays + 1 + d);
        }
        foreach (var b in w.Buildings)
        {
            if (b is null || b.Abandoned || b.Industry == IndustryKind.None) continue;
            into[(int)b.Industry].Jobs += b.Capacity;
            into[(int)b.Industry].Staff += b.Occupants;
        }
    }
}

/// <summary>The kinds of industry, a row each: how the market went, how much firms want to come, and the posts there are, the filled ones solid.</summary>
public sealed partial class IndustryPanel() : Chart(Head + 4 * Row)
{
    private const float Head = 18, Row = 26, Market = 28, MarketWide = 84, Demand = 124, DemandWide = 60, Posts = 196;
    private static readonly IndustryKind[] Kinds = [.. IndustrySpecs.All];
    private IndustryFigures[] _all = [];

    /// <summary>The text key a kind shares with its tool.</summary>
    public static string KeyOf(IndustryKind k) => k switch { IndustryKind.Logistics => "IndL", IndustryKind.Electronics => "IndE", IndustryKind.Headquarters => "IndH", _ => "IndM" };

    public void Set(IndustryFigures[] all)
    {
        _all = all;
        QueueRedraw();
    }

    /// <summary>Firms that are already here keep their figures even when no more would come.</summary>
    private static bool Closed(in IndustryFigures f) => f.Block != IndustryBlock.None && f.Jobs == 0;

    protected override string? At(Vector2 at)
    {
        var i = (int)Mathf.Floor((at.Y - Head) / Row);
        if (_all.Length == 0) return null;
        if (i < 0 || i >= Kinds.Length) return L10n.Tip(at.X < Demand - 6 ? "ind.market" : at.X < Posts - 6 ? "ind.demand" : "ind.jobs");
        var f = _all[(int)Kinds[i]];
        var name = L10n.T(KeyOf(Kinds[i]));
        if (at.X < Market) return L10n.Tip(KeyOf(Kinds[i]));
        if (at.X < Demand - 6) return $"{name}\n{L10n.Tip("ind.market")}";
        if (Closed(f)) return $"{name}\n{L10n.T("ind.closed")}\n{L10n.T("block." + f.Block)}";
        if (at.X < Posts - 6) return $"{name}  {f.Demand * 100:+0;-0;0}%\n{L10n.Tip("ind.demand")}";
        return $"{name}\n{L10n.T("ind.jobs")}  {f.Jobs:#,0}\n{L10n.T("ind.open")}  {(f.Jobs > 0 ? $"{(f.Jobs - f.Staff) * 100f / f.Jobs:0}%" : "–")}\n{L10n.T("ind.open.d")}";
    }

    public override void _Draw()
    {
        void Icon(string icon, float x, float y, float size, Color color) => DrawTextureRect(Icons.Texture(icon, 32, color), new Rect2(x, y, size, size), false);
        Icon("globe", Market, 0, 14, Pale);
        Icon("arrowUp", Demand + DemandWide / 2 - 7, 0, 14, Pale);
        Icon("job", Posts, 0, 14, Pale);
        if (_all.Length == 0) return;
        var most = 1;
        foreach (var k in Kinds) most = Math.Max(most, _all[(int)k].Jobs);
        var room = Size.X - Posts - WidthOf("88,888") - 6;
        for (var i = 0; i < Kinds.Length; i++)
        {
            ref var f = ref _all[(int)Kinds[i]];
            var color = Palette.Industry(Kinds[i]);
            var top = Head + i * Row + 3;
            var high = Row - 6;
            Icon("zoneI", 0, top, 20, color);
            var box = new Rect2(Market, top, MarketWide, high);
            DrawRect(box, new Color(1, 1, 1, 0.05f));
            for (var d = 1; d < f.Market.Length; d++) DrawLine(Of(f, d - 1, box), Of(f, d, box), Domains.Grade((f.Market[^1] - 0.6f) / 0.4f), 2, true);
            DrawCircle(Of(f, f.Market.Length - 1, box), 2.6f, Colors.White);
            if (Closed(f))
            {
                Icon("minus", Demand, top + 2, 15, Pale);
                Write(L10n.T("block." + f.Block), Demand + 20, top + 14, Pale);
                continue;
            }
            var mid = Demand + DemandWide / 2;
            DrawRect(new Rect2(Demand, top, DemandWide, high), new Color(1, 1, 1, 0.05f));
            var wide = Mathf.Clamp(f.Demand, -1, 1) * DemandWide / 2;
            DrawRect(new Rect2(wide < 0 ? mid + wide : mid, top, Mathf.Abs(wide), high), wide < 0 ? color.Darkened(0.35f) : color);
            DrawLine(new Vector2(mid, top), new Vector2(mid, top + high), new Color(1, 1, 1, 0.5f), 1);
            var (all, staff) = (room * f.Jobs / most, room * f.Staff / most);
            if (f.Jobs > 0) DrawRect(new Rect2(Posts, top, Mathf.Max(2, all), high).Grow(-0.5f), color, false, 1);
            DrawRect(new Rect2(Posts, top, staff, high), color);
            Write(f.Jobs.ToString("#,0"), Posts + all + 6, top + 14, Colors.White);
        }
    }

    private static Vector2 Of(in IndustryFigures f, int day, Rect2 box) =>
        new(box.Position.X + 3 + day * (box.Size.X - 6) / (f.Market.Length - 1), box.End.Y - 3 - Mathf.Clamp((f.Market[day] - 0.6f) / 0.4f, 0, 1) * (box.Size.Y - 6));
}
