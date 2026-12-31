using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <param name="InCash">The credit that came with the metro does not pay for it.</param>
/// <summary>What the player is about to buy for the metro, or to sell: then the cost and the upkeep are what comes back, below 0.</summary>
public sealed record MetroQuote(string Title, long Cost, long Daily, int BreakEven = 0, string Detail = "", bool InCash = false)
{
    public bool Sells => Cost < 0;
}

/// <summary>The question asked before metro money is spent, and the warning that the city is about to go broke.</summary>
public partial class Hud
{
    private PanelContainer _pay = null!, _warn = null!;
    private Label _payTitle = null!, _payDetail = null!, _payCostName = null!, _payDailyName = null!, _payCost = null!, _payDaily = null!, _payEven = null!, _payCash = null!, _payBond = null!, _payRoom = null!, _payCredit = null!, _payCreditName = null!;
    private Control _payCreditRow = null!;
    private Control _payEvenRow = null!;
    /// <summary>Cash or bond: nothing to choose when something is sold.</summary>
    private Control _payHow = null!;
    private CheckBox _payByCash = null!, _payByBond = null!;
    private Button _payYes = null!;
    private MetroQuote? _quote;
    private Action<bool>? _payDone;
    private int _negativeDays;
    private double _warnLeft;

    private void BuildPay(Control root)
    {
        var soft = new Color(0.8f, 0.85f, 0.92f);
        _pay = NewPanel(root, 0.96f);
        _pay.Visible = false;
        var col = new VBoxContainer { CustomMinimumSize = new Vector2(400, 0) };
        col.AddThemeConstantOverride("separation", 10);
        _pay.AddChild(col);
        _payTitle = NewLabel(col, 20);
        _payDetail = NewLabel(col, 16, soft);

        HBoxContainer Row(string key)
        {
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 10);
            col.AddChild(r);
            var name = NewLabel(r, 16, soft);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            Localized(() => name.Text = L10n.T(key));
            Tip(r, key);
            return r;
        }
        var cost = Row("pay.cost");
        _payCostName = cost.GetChild<Label>(0);
        _payCost = NewLabel(cost, 18);
        _payCreditRow = Row("pay.credit");
        _payCreditName = _payCreditRow.GetChild<Label>(0);
        _payCredit = NewLabel(_payCreditRow, 18, Palette.Good.Lightened(0.25f));
        var daily = Row("pay.daily");
        _payDailyName = daily.GetChild<Label>(0);
        _payDaily = NewLabel(daily, 18);
        var even = Row("pay.even");
        _payEvenRow = even;
        _payEven = NewLabel(even, 18);
        var how = new VBoxContainer();
        how.AddThemeConstantOverride("separation", 10);
        col.AddChild(how);
        _payHow = how;
        how.AddChild(new HSeparator());

        var group = new ButtonGroup();
        CheckBox Choice(string key, out Label value)
        {
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 10);
            how.AddChild(r);
            var box = new CheckBox { ButtonGroup = group, FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            box.AddThemeFontSizeOverride("font_size", 17);
            // the engine's own empty circle is too dark to see on this panel
            box.AddThemeIconOverride("radio_checked", Icons.Texture("choiceOn", 24, new Color(0.45f, 0.7f, 1f)));
            box.AddThemeIconOverride("radio_unchecked", Icons.Texture("choiceOff", 24, new Color(0.8f, 0.85f, 0.92f)));
            box.AddThemeIconOverride("radio_checked_disabled", Icons.Texture("choiceOn", 24, new Color(0.45f, 0.48f, 0.55f)));
            box.AddThemeIconOverride("radio_unchecked_disabled", Icons.Texture("choiceOff", 24, new Color(0.45f, 0.48f, 0.55f)));
            Localized(() => box.Text = L10n.T(key));
            Tip(box, key);
            r.AddChild(TouchMode.Fit(box));
            value = NewLabel(r, 16, soft);
            return box;
        }
        _payByCash = Choice("pay.cash", out _payCash);
        _payByBond = Choice("pay.bond", out _payBond);
        _payRoom = NewLabel(how, 14, soft);
        _payRoom.HorizontalAlignment = HorizontalAlignment.Right;

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 10);
        col.AddChild(row);
        AskButton(row, "ask.no", new Color(1, 1, 1, 0.12f)).Pressed += () => AnswerPay(false);
        _payYes = AskButton(row, "pay.yes", new Color(0.25f, 0.5f, 0.95f));
        _payYes.Pressed += () => AnswerPay(true);

        _warn = NewPanel(root, 0.95f);
        _warn.Visible = false;
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 12);
        _warn.AddChild(line);
        NewIcon(line, "broken", 28, Palette.Bad);
        var text = NewLabel(line, 18);
        Localized(() => text.Text = string.Format(L10n.T("warn.negative"), Specs.BankruptDays));
    }

    /// <summary>Shows what metro works cost and asks whether to pay in cash or with a bond; <paramref name="yes"/> is told which (true = bond).</summary>
    public void AskPay(MetroQuote quote, Action<bool> yes)
    {
        if (_ask.Visible) Answer(false);
        _quote = quote;
        _payDone = yes;
        var (cash, bond) = RefreshPay();
        _payByCash.ButtonPressed = cash || !bond;
        _payByBond.ButtonPressed = !cash && bond;
        RefreshPay();
        _pay.Visible = true;
    }

    internal void AnswerPay(bool yes)
    {
        if (!_pay.Visible || yes && _payYes.Disabled) return;
        _pay.Visible = false;
        var done = _payDone;
        _payDone = null;
        if (yes) done?.Invoke(_payByBond.ButtonPressed);
    }

    /// <summary>Takes any question off the screen unanswered: the city it was about is gone.</summary>
    public void DropQuestions()
    {
        AnswerPay(false);
        if (_ask.Visible) Answer(false);
    }

    /// <summary>Money moves while the question is open, so what can be afforded is worked out afresh every frame.</summary>
    private (bool cash, bool bond) RefreshPay()
    {
        if (_quote is not { } q) return default;
        long money = 0, room = 0, income = 0, bill = 0, credit = 0;
        var canBond = false;
        _main.Host.ReadLocked(w => (money, room, income, canBond) = (w.Budget.Money, w.Budget.BondRoom, w.Budget.LastIncome, false));
        _main.Host.ReadLocked(w =>
        {
            // what is sold goes back to the credit as far as that paid for it
            credit = q.Sells ? w.CreditBack((int)(-q.Cost / MetroNetwork.TrainResale)) : q.InCash ? 0 : q.Cost - w.MetroBill(q.Cost);
            bill = q.Sells ? 0 : q.Cost - credit;
            canBond = w.Budget.CanIssueBond(bill);
        });
        var canCash = money >= bill;
        _payTitle.Text = L10n.T(q.Title);
        _payDetail.Visible = q.Detail != "";
        _payDetail.Text = q.Detail;
        _payCostName.Text = L10n.T(q.Sells ? "pay.back" : "pay.cost");
        _payDailyName.Text = L10n.T(q.Sells ? "pay.saves" : "pay.daily");
        _payYes.Text = L10n.T(q.Sells ? "pay.sell" : "pay.yes");
        _payHow.Visible = bill > 0;
        // nothing is left to borrow for
        if (bill == 0 && !q.Sells) _payByCash.ButtonPressed = true;
        _payCreditRow.Visible = credit > 0;
        _payCreditName.Text = L10n.T(q.Sells ? "pay.credit.back" : "pay.credit");
        _payCredit.Text = (q.Sells ? "$" : "−$") + credit.ToString("#,0");
        _payCost.Text = "$" + Math.Abs(q.Cost).ToString("#,0");
        _payDaily.Text = (q.Sells ? "$" : q.Daily > 0 ? "−$" : q.Daily < 0 ? "+$" : "$") + Math.Abs(q.Daily).ToString("#,0");
        _payDaily.AddThemeColorOverride("font_color", (q.Sells ? Palette.Good : Palette.Bad).Lightened(0.25f));
        _payEvenRow.Visible = q.BreakEven > 0;
        _payEven.Text = q.BreakEven.ToString("#,0") + " " + L10n.T("pay.people");
        _payCash.Text = string.Format(L10n.T(canCash ? "pay.has" : "pay.short"), money.ToString("#,0"));
        _payBond.Text = string.Format(L10n.T("pay.daily30"), Budget.BondPayment(bill).ToString("#,0"), Specs.BondDays);
        _payRoom.Text = income <= 0 ? L10n.T("pay.noIncome") : string.Format(L10n.T(canBond ? "pay.room" : "pay.roomShort"), room.ToString("#,0"));
        _payRoom.AddThemeColorOverride("font_color", canBond ? new Color(0.8f, 0.85f, 0.92f) : Palette.Bad.Lightened(0.25f));
        _payCash.AddThemeColorOverride("font_color", canCash ? new Color(0.8f, 0.85f, 0.92f) : Palette.Bad.Lightened(0.25f));
        _payByCash.Disabled = !canCash;
        _payByBond.Disabled = !canBond;
        _payYes.Disabled = !q.Sells && !(_payByBond.ButtonPressed ? canBond : canCash);
        _payYes.Modulate = new Color(1, 1, 1, _payYes.Disabled ? 0.4f : 1);
        return (canCash, canBond);
    }

    /// <summary>Warns for a few seconds when the books close below zero for the first time.</summary>
    private void RefreshWarning(int negativeDays, bool bankrupt, double delta)
    {
        if (negativeDays > 0 && _negativeDays == 0) _warnLeft = 8;
        if (negativeDays == 0 || bankrupt) _warnLeft = 0;
        _negativeDays = negativeDays;
        _warnLeft = Math.Max(0, _warnLeft - delta);
        _warn.Visible = _warnLeft > 0;
    }
}
