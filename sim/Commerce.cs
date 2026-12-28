namespace OpenCity.Sim;

/// <summary>Figures of commerce under one name. Those of the shops are <see cref="ShopSpecs"/>; the rest belong to the shoppers, their trips and the land.</summary>
public static class CommerceSpecs
{
    /// <summary>A mall with this many times the customers it needs is full.</summary>
    public const float FullRate = ShopSpecs.FullRate;
    /// <inheritdoc cref="ShopSpecs.TopTrade"/>
    public const float TopTrade = ShopSpecs.TopTrade;
    /// <summary>Dollars the city gets for each shopper from outside who finds something to buy.</summary>
    public const int OutsiderPays = 4;

    /// <summary>Days a mall that just opened, grew or shrank is left in peace.</summary>
    public const int GraceDays = MallState.GraceDays;
    /// <summary>Below this share of the customers it needs a mall has a weak day; after so many in a row it may shrink.</summary>
    public const float WeakRate = ShopSpecs.WeakRate;
    public const int WeakDaysToShrink = ShopSpecs.WeakDaysToShrink;

    /// <summary>A corner shop serves homes this many cells around it, as a park does.</summary>
    public const int CornerShopRadius = ShopSpecs.CornerShopRadius;

    /// <summary>Customers a day a mall of this level needs to do well.</summary>
    public static int CustomersNeeded(int level) => ShopSpecs.CustomersNeeded(level);

    /// <summary>Shares a mall of this level holds when full.</summary>
    public static int StockCap(int level) => ShopSpecs.StockCap(level);

    /// <summary>Shares a lorry brings to a mall of this level.</summary>
    public static int LoadSize(int level) => ShopSpecs.LoadSize(level);

    /// <summary>A mall orders more once its stock and what is on the way fall below this share of its cap.</summary>
    public const float ReorderShare = ShopSpecs.ReorderShare;
}
