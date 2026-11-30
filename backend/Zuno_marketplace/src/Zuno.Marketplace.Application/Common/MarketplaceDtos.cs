namespace Zuno.Marketplace.Application.Common;

/// <summary>A post as its business sees it. Enums travel as their names.</summary>
public class MarketplacePostDto
{
    public Guid Id { get; set; }

    public Guid CategoryId { get; set; }

    public string CategoryName { get; set; } = string.Empty;

    public string? CategoryIconName { get; set; }

    public Guid? SubCategoryId { get; set; }

    public string? SubCategoryName { get; set; }

    public string Kind { get; set; } = string.Empty;

    /// <summary>As shown: an Active post whose end has passed comes back <c>Expired</c>.</summary>
    public string Status { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public decimal? Price { get; set; }

    public string? PriceUnit { get; set; }

    public string TradeType { get; set; } = string.Empty;

    public int? MinOrderQuantity { get; set; }

    public int? Quantity { get; set; }

    /// <summary>A product only: how many in one item sold, e.g. 3 for a pack of 3.</summary>
    public int? PackQuantity { get; set; }

    /// <summary><c>New</c> or <c>Used</c> in a category that keeps stock; null elsewhere.</summary>
    public string? Condition { get; set; }

    /// <summary>A new item at 0 stock: listed, but customers do not see it.</summary>
    public bool IsOutOfStock { get; set; }

    /// <summary>Whether the menu offers "Update stock": a new item not yet closed.</summary>
    public bool CanUpdateStock { get; set; }

    public decimal? OriginalPrice { get; set; }

    public DateTimeOffset? StartsAt { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    public string? ContactPhone { get; set; }

    public Guid DistrictId { get; set; }

    public string DistrictName { get; set; } = string.Empty;

    public Guid StateId { get; set; }

    public string StateName { get; set; } = string.Empty;

    public string? Area { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    /// <summary>The category's own details, by field key.</summary>
    public Dictionary<string, string> Attributes { get; set; } = [];

    /// <summary>Details the business named itself, in its order.</summary>
    public List<MarketplaceCustomDetailDto> CustomDetails { get; set; } = [];

    /// <summary>A new product's colours and sizes with their stock.</summary>
    public List<MarketplaceVariantDto> Variants { get; set; } = [];

    public bool DeliversEverywhere { get; set; } = true;

    /// <summary>The state it ships in when not all over India; no districts means the whole state.</summary>
    public Guid? DeliveryStateId { get; set; }

    public List<Guid> DeliveryDistrictIds { get; set; } = [];

    public List<MarketplacePostMediaDto> Media { get; set; } = [];

    /// <summary>The moves the business may make now, in menu order (from the transitions table).</summary>
    public List<MarketplacePostActionDto> Actions { get; set; } = [];

    public DateTimeOffset CreatedDate { get; set; }
}

public class MarketplaceCustomDetailDto
{
    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}

public class MarketplaceVariantDto
{
    public Guid Id { get; set; }

    public string? Colour { get; set; }

    public string? Size { get; set; }

    /// <summary>"Red · M".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Null sells at the post's price.</summary>
    public decimal? Price { get; set; }

    public int Stock { get; set; }

    /// <summary>False when the business has switched it off: not sold, its stock not counted.</summary>
    public bool IsActive { get; set; }

    /// <summary>Its own details, in the business's order — "Border: Zari".</summary>
    public List<MarketplaceCustomDetailDto> CustomDetails { get; set; } = [];

    /// <summary>Its own photos by slot — the product in this colour / size.</summary>
    public List<MarketplacePostMediaDto> Media { get; set; } = [];
}

public class MarketplacePostMediaDto
{
    public string Url { get; set; } = string.Empty;

    public short SortOrder { get; set; }
}

public class MarketplacePostActionDto
{
    public string ToStatus { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool NeedsConfirm { get; set; }
}

/// <summary>One page of a business's posts.</summary>
public class MarketplacePostPageDto
{
    public List<MarketplacePostDto> Items { get; set; } = [];

    public int Page { get; set; }

    public int PageSize { get; set; }

    public int TotalCount { get; set; }
}

/// <summary>The business home screen's Marketplace tiles and the plan banner.</summary>
public class MarketplaceSummaryDto
{
    public int Active { get; set; }

    public int Paused { get; set; }

    /// <summary>
    /// The Products group's Live tile, item by item: each live product's main colour / size and every
    /// other one on sale (one for a product with none). <see cref="Active"/> counts every post, as the
    /// plan does.
    /// </summary>
    public int LiveItems { get; set; }

    /// <summary>The B2B tile: live B2B posts.</summary>
    public int LiveWholesale { get; set; }

    /// <summary>The B2B Inactive tile: B2B posts switched off (paused).</summary>
    public int InactiveWholesale { get; set; }

    /// <summary>The Food tile: live food offers.</summary>
    public int LiveFood { get; set; }

    /// <summary>The Food Inactive tile: food offers switched off, or whose time is over.</summary>
    public int InactiveFood { get; set; }

    /// <summary>The Ads tile: live adverts.</summary>
    public int LiveAds { get; set; }

    /// <summary>The Ads Inactive tile: adverts switched off (an advert whose dates are over is Expired).</summary>
    public int InactiveAds { get; set; }

    /// <summary>Food left: the portions still offered in the food offers running now.</summary>
    public int FoodPortionsLeft { get; set; }

    /// <summary>Food offers whose time is over (counted in <see cref="InactiveFood"/> too).</summary>
    public int ExpiredFood { get; set; }

    /// <summary>The Ads Expired tile: adverts whose dates are over.</summary>
    public int ExpiredAds { get; set; }

    /// <summary>
    /// The Products Inactive tile, item by item: every colour / size of a paused product (one for a
    /// product with
    /// none) and each one switched off on a live product. B2B, food and ads have their own tiles.
    /// </summary>
    public int Inactive { get; set; }

    public int Expired { get; set; }

    public int Closed { get; set; }

    public int Sold { get; set; }

    /// <summary>The same counts per main category the business has posted in.</summary>
    public List<MarketplaceCategoryCountDto> Categories { get; set; } = [];

    /// <summary>
    /// Only for apps before 1.23, which read a Marketplace-only plan here and fail without it. The
    /// plan now lives in the Service API over all three areas and is enforced there; this always
    /// leaves room, so an old app never blocks and the server alone decides.
    /// </summary>
    public LegacyMarketplacePlanDto Plan { get; set; } = new();
}

/// <summary>The shape apps before 1.23 expect; see <see cref="MarketplaceSummaryDto.Plan"/>.</summary>
public class LegacyMarketplacePlanDto
{
    public string Code { get; set; } = "basic";

    public string Name { get; set; } = "Basic";

    public decimal Price { get; set; }

    public int MaxActivePosts { get; set; }

    public int UsedActivePosts { get; set; }

    public DateTimeOffset? EndsAt { get; set; }
}

/// <summary>A main category's posts by shown status, for the Orders › Marketplace chips.</summary>
public class MarketplaceCategoryCountDto
{
    public Guid CategoryId { get; set; }

    public int Active { get; set; }

    public int Paused { get; set; }

    public int Expired { get; set; }

    public int Closed { get; set; }

    public int Sold { get; set; }
}


public class MarketplaceCategoryDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The few letters the category squares show; the name when there is none.</summary>
    public string ShortName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Slug { get; set; } = string.Empty;

    public string? IconName { get; set; }

    public string Kind { get; set; } = string.Empty;

    /// <summary><c>RetailOnly</c>, <c>WholesaleOnly</c> or <c>Either</c>.</summary>
    public string TradeMode { get; set; } = string.Empty;

    /// <summary>Posts here say New or Used; new items keep a stock count, used ones are marked Sold.</summary>
    public bool TracksStock { get; set; }

    public short DisplayOrder { get; set; }

    public bool IsActive { get; set; }

    public List<MarketplaceSubCategoryDto> SubCategories { get; set; } = [];

    public List<MarketplaceCategoryFieldDto> Fields { get; set; } = [];
}

public class MarketplaceSubCategoryDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    public string? IconName { get; set; }

    public short DisplayOrder { get; set; }

    public bool IsActive { get; set; }
}

public class MarketplaceCategoryFieldDto
{
    public Guid Id { get; set; }

    /// <summary>The one sub-category it is asked for; null for the whole category.</summary>
    public Guid? SubCategoryId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public string FieldType { get; set; } = string.Empty;

    public List<string> Options { get; set; } = [];

    public string? Unit { get; set; }

    public bool IsRequired { get; set; }

    public short DisplayOrder { get; set; }

    public bool IsActive { get; set; }
}

/// <summary>The reference lists and limits the app draws the Marketplace screens from.</summary>
public class MarketplaceOptionsDto
{
    public List<MarketplaceOptionDto> Kinds { get; set; } = [];

    /// <summary>How a category may sell, named for the super admin.</summary>
    public List<MarketplaceOptionDto> TradeModes { get; set; } = [];

    /// <summary>New and Used, with the line under each on the post form.</summary>
    public List<MarketplaceOptionDto> Conditions { get; set; } = [];

    public List<MarketplaceOptionDto> Statuses { get; set; } = [];

    public int ImageSlots { get; set; }

    /// <summary>Photo slots per colour / size.</summary>
    public int VariantImageSlots { get; set; }

    /// <summary>The units a B2B post can be sold in, in order.</summary>
    public List<string> WholesaleUnits { get; set; } = [];

    public int MaxFoodOfferHours { get; set; }

    public int MaxAdDays { get; set; }

    public decimal MaxPrice { get; set; }

    public int MaxQuantity { get; set; }

    /// <summary>How far ahead a food offer or advert may start; the date pickers end there.</summary>
    public int MaxStartDaysAhead { get; set; }

    /// <summary>How long each text may be, so the form stops where the server would.</summary>
    public MarketplaceTextLimitsDto TextLimits { get; set; } = new();

    /// <summary>Product order statuses with their colours, in the order the chips show them.</summary>
    public List<MarketplaceOptionDto> OrderStatuses { get; set; } = [];

    /// <summary>B2B request statuses with their colours.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("b2bRequestStatuses")]
    public List<MarketplaceOptionDto> B2BRequestStatuses { get; set; } = [];

    /// <summary>Cash on delivery and online pay, with the line under each.</summary>
    public List<MarketplaceOptionDto> PaymentMethods { get; set; } = [];

    /// <summary>The couriers the ship sheet offers, "Other" last.</summary>
    public List<Orders.MarketplaceCourierDto> Couriers { get; set; } = [];

    /// <summary>A delivered order with no review closes by itself after this many days.</summary>
    public int AutoCloseDays { get; set; }
}

public class MarketplaceOptionDto
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>The app's status colour; null on a list without colours.</summary>
    public string? Tone { get; set; }

    /// <summary>A line under the name; null on a list without one.</summary>
    public string? Detail { get; set; }

    /// <summary>
    /// On an order or B2B request status: an order here waits on the business (to confirm, ship,
    /// deliver; to accept or decline). Only these count on the business's tab badge — a delivered,
    /// closed or cancelled one does not. Null on other lists.
    /// </summary>
    public bool? BusinessActs { get; set; }
}
