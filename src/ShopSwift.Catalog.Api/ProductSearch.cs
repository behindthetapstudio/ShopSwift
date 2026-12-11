using Azure;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Indexes.Models;
using Azure.Search.Documents.Models;
using Microsoft.EntityFrameworkCore;
using ShopSwift.Contracts;

// Episode 14: product search with Azure AI Search (Free tier: 3 indexes, 50 MB, no SLA — perfect for learning).
// Why not just SQL LIKE? Search understands typos ("earbuds" vs "ear buds"), ranks by relevance,
// and searches name, description and category at once.
public class ProductSearch(IConfiguration config, ILogger<ProductSearch> logger)
{
    private const string IndexName = "products";
    private readonly Uri? _endpoint = config["Search:Endpoint"] is { Length: > 0 } e ? new Uri(e) : null;
    private Azure.Core.TokenCredential Credential => new Azure.Identity.DefaultAzureCredential();

    public async Task<List<ProductDto>> SearchAsync(string q, CatalogDb db)
    {
        if (string.IsNullOrWhiteSpace(q)) return [];
        if (_endpoint is null)
        {
            var like = $"%{q.Trim()}%";
            return await db.Products.AsNoTracking()
                .Where(p => EF.Functions.Like(p.Name, like) || EF.Functions.Like(p.Description, like) || EF.Functions.Like(p.Category, like))
                .Select(p => p.ToDto()).ToListAsync();
        }

        var client = new SearchClient(_endpoint, IndexName, Credential);
        var options = new SearchOptions { Size = 20, QueryType = SearchQueryType.Simple, SearchMode = SearchMode.Any };
        var results = await client.SearchAsync<SearchDoc>($"{q}~ {q}*", options);   // "~" = fuzzy (typos), "*" = prefix
        var ids = new List<int>();
        await foreach (var r in results.Value.GetResultsAsync()) ids.Add(int.Parse(r.Document.Id));
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync();
        return ids.Select(id => products.First(p => p.Id == id).ToDto()).ToList();   // keep the relevance order
    }

    public async Task<int> ReindexAsync(CatalogDb db)
    {
        if (_endpoint is null) return 0;
        var admin = new SearchIndexClient(_endpoint, Credential);
        await admin.CreateOrUpdateIndexAsync(new SearchIndex(IndexName, new FieldBuilder().Build(typeof(SearchDoc))));

        var docs = await db.Products.AsNoTracking()
            .Select(p => new SearchDoc { Id = p.Id.ToString(), Name = p.Name, Description = p.Description, Category = p.Category, Price = (double)p.Price })
            .ToListAsync();
        await admin.GetSearchClient(IndexName).MergeOrUploadDocumentsAsync(docs);
        logger.LogInformation("Indexed {Count} products", docs.Count);
        return docs.Count;
    }

    public class SearchDoc
    {
        [SimpleField(IsKey = true)] public string Id { get; set; } = "";
        [SearchableField(AnalyzerName = LexicalAnalyzerName.Values.EnMicrosoft)] public string Name { get; set; } = "";
        [SearchableField(AnalyzerName = LexicalAnalyzerName.Values.EnMicrosoft)] public string Description { get; set; } = "";
        [SearchableField(IsFilterable = true, IsFacetable = true)] public string Category { get; set; } = "";
        [SimpleField(IsFilterable = true, IsSortable = true)] public double Price { get; set; }
    }
}
