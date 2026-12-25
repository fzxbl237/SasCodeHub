using SasCodeHub.Models;

namespace SasCodeHub.Services;

/// <summary>The repository operations the UI uses. Metadata and search come from the catalog; code and images from the document store.</summary>
public interface IPostService
{
    IReadOnlyList<PostCard> GetCards(PostQuery query);

    PostDetail? GetDetail(string id, bool countView = true);

    IReadOnlyList<CodePost> GetRelated(string id, int limit = 3);

    LibraryStats GetStats();

    IReadOnlyList<CategoryCount> GetCategoryCounts(bool favoritesOnly = false);

    IReadOnlyList<string> GetPopularTags(bool favoritesOnly = false, int limit = 16);

    CodePost Create(PostDraft draft);

    CodePost Update(string id, PostDraft draft);

    bool Delete(string id);

    bool ToggleFavorite(string id);

    DatabaseInfo GetDatabaseInfo();

    void ResetDemoData();

    void ClearAll();
}
