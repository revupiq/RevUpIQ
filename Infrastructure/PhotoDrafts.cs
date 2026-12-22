using Microsoft.Extensions.Caching.Memory;

namespace RevUpIQ.Admin.Infrastructure
{
    // Photos uploaded to the Photo Guess "Generate with AI" panel, kept in memory between
    // Generate and Import so a photo that isn't imported never reaches the storage bucket.
    // They are gone after a few hours or when the server restarts.
    public static class PhotoDrafts
    {
        public const string Expired = "The uploaded photo is no longer available. Add it again and generate again.";

        public record Draft(byte[] Bytes, string Extension)
        {
            public string ContentType => Extension == ".jpg" ? "image/jpeg" : "image/" + Extension[1..];
        }

        private const string Prefix = "draft:";
        private static readonly TimeSpan Lifetime = TimeSpan.FromHours(4);
        private static readonly MemoryCache Cache = new(new MemoryCacheOptions { SizeLimit = 200_000_000 });

        // Keeps the photo and returns the link that stands for it in a preview row
        public static string Add(byte[] bytes, string extension)
        {
            var id = Guid.NewGuid();
            Cache.Set(id, new Draft(bytes, extension), new MemoryCacheEntryOptions
            {
                Size = bytes.Length,
                SlidingExpiration = Lifetime,
            });
            return Prefix + id;
        }

        public static Guid? Id(string? link) =>
            link?.StartsWith(Prefix) == true && Guid.TryParse(link[Prefix.Length..], out var id) ? id : null;

        public static Draft? Get(Guid? id) => id is { } key && Cache.TryGetValue(key, out Draft? draft) ? draft : null;
    }
}
