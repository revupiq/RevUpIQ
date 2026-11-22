using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace RevUpIQ.Admin.Models.Division
{
    [Table("divisions")]
    public class DivisionDto : BaseModel
    {
        [PrimaryKey("id", shouldInsert: false)]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;

        [Column("logo_url")]
        public string? LogoUrl { get; set; }

        [Column("purchase_icon_url")]
        public string? PurchaseIconUrl { get; set; }

        [Column("sort_index")]
        public int SortIndex { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        // While inactive, shown on the app's subscription page as "Coming Soon" instead
        // of hidden (supabase/migrations/202611200001_division_coming_soon.sql). Only
        // SetComingSoon writes it, so saving other fields never resets it.
        [Column("coming_soon", ignoreOnInsert: true, ignoreOnUpdate: true)]
        public bool ComingSoon { get; set; }

        // The All Divisions Pass (the app repo's 202611200003_all_divisions_pass.sql): a
        // hidden row whose store products unlock every active division. It is never
        // activated, deleted or ordered like a division; only its icons and store IDs change.
        [Column("is_pass", ignoreOnInsert: true, ignoreOnUpdate: true)]
        public bool IsPass { get; set; }

        // The pass only: whether the app's subscription page sells it (the app repo's
        // 202611220001_pass_on_sale.sql). Off, players who have it keep it until it ends.
        // Only SetPassOnSale writes it.
        [Column("pass_on_sale", ignoreOnInsert: true, ignoreOnUpdate: true)]
        public bool PassOnSale { get; set; }

        // Store subscription IDs the app buys for this division. On Google Play it is one
        // subscription; the plan sold is its "yearly-plan" base plan.
        [Column("google_product_id")]
        public string? GoogleProductId { get; set; }

        // Monthly is no longer sold and the admin doesn't edit it. Saved IDs stay so the
        // backend can still match existing monthly subscribers' purchases to this division.
        [Column("apple_product_id_monthly")]
        public string? AppleProductIdMonthly { get; set; }

        [Column("apple_product_id_annual")]
        public string? AppleProductIdAnnual { get; set; }
    }
}
