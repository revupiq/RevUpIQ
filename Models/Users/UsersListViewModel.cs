using System.Collections.Generic;

namespace RevUpIQ.Admin.Models.Users
{
    public class UsersListViewModel
    {
        public List<AuthUser> Users { get; set; } = new();
        public int Page { get; set; }
        public int PerPage { get; set; }
        public bool HasNextPage { get; set; }
        public string Profile { get; set; } = "all";

        // Subscription status filter: "all", "active", "subscribed", "trial",
        // "canceling", "billing-issue", "free", "inactive" or "banned"
        public string Status { get; set; } = "all";

        // How many users match the filters (every page), or null when unknown
        public int? TotalCount { get; set; }
    }
}
