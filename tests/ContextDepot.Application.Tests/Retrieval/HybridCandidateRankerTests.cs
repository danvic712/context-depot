using ContextDepot.Application.Bootstrap.Dtos;
using ContextDepot.Application.Retrieval;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;

namespace ContextDepot.Application.Tests.Retrieval;

public sealed class HybridCandidateRankerTests
{
    [Fact]
    public void Exact_key_match_is_ranked_before_higher_semantic_candidate()
    {
        var workspaceId = Guid.CreateVersion7();
        var exact = Context(workspaceId, "project.database", "PostgreSQL is the database.");
        var semantic = Context(workspaceId, "project.storage", "PostgreSQL is the database.");
        var ranker = new HybridCandidateRanker();

        var ranked = ranker.RankContexts(
            [exact, semantic],
            "project.database",
            new Dictionary<Guid, string> { [workspaceId] = "projects/context-depot" },
            new Dictionary<Guid, double> { [exact.Id] = 0.10, [semantic.Id] = 0.99 });

        Assert.Equal(exact.Id, ranked[0].Context.Id);
        Assert.True(ranked[0].IsExactMatch);
        Assert.False(ranked[1].IsExactMatch);
    }

    [Fact]
    public void Exact_document_path_is_ranked_before_higher_semantic_candidate()
    {
        var workspaceId = Guid.CreateVersion7();
        var exact = Document(workspaceId, Guid.CreateVersion7(), "docs/database.md");
        var semantic = Document(workspaceId, Guid.CreateVersion7(), "docs/storage.md");
        var ranker = new HybridCandidateRanker();

        var ranked = ranker.RankDocuments(
            [exact, semantic],
            "docs/database.md",
            new Dictionary<Guid, string> { [workspaceId] = "projects/context-depot" },
            new Dictionary<Guid, double> { [exact.Id] = 0.10, [semantic.Id] = 0.99 });

        Assert.Equal(exact.Id, ranked[0].Document.Id);
        Assert.True(ranked[0].IsExactMatch);
        Assert.False(ranked[1].IsExactMatch);
    }

    [Fact]
    public void Chinese_document_content_has_a_lexical_score()
    {
        var workspaceId = Guid.CreateVersion7();
        var document = Document(workspaceId, Guid.CreateVersion7(), "docs/readme.md") with
        {
            Content = "数据库已配置。"
        };

        var ranked = new HybridCandidateRanker().RankDocuments(
            [document],
            "数据库",
            new Dictionary<Guid, string> { [workspaceId] = "projects/context-depot" });

        Assert.True(Assert.Single(ranked).LexicalScore > 0);
    }

    [Fact]
    public void Scope_only_supplies_subject_for_an_unambiguous_question()
    {
        const string query = "生产环境请求超时";
        Assert.Equal("orders", RequestTimeout.ScopedQuery(query, "projects/orders")?.Subject);
        Assert.Null(RequestTimeout.ScopedQuery(query, null));
        Assert.Null(RequestTimeout.ScopedQuery("生产环境和开发环境请求超时", "projects/orders"));
        Assert.Equal("billing", RequestTimeout.ScopedQuery("billing 生产环境请求超时", "projects/orders")?.Subject);
    }

    [Theory]
    [InlineData("projects/orders 生产环境请求超时", true)]
    [InlineData("projects/orders 数据保留期限", false)]
    [InlineData("projects/orders timeout", true)]
    [InlineData("projects/orders vacuum", false)]
    public void Path_only_noise_does_not_reach_final_results(string query, bool relevant)
    {
        var space = Guid.NewGuid();
        var paths = new Dictionary<Guid, string> { [space] = "projects/orders" };
        var expected = Context(space, "time.limit", "生产环境请求超时 timeout");
        var candidates = new[] { Context(space, "db", "PostgreSQL"), expected };
        var evidence = RetrievalCandidateComposer.AnalyzeLexical(candidates, [], paths, query,
            ContextDepot.Application.Bootstrap.BootstrapQueryTokenizer.Tokenize(query));
        var result = RetrievalCandidateComposer.Compose(new(candidates, [], [], []), evidence,
            new(paths, query, new(), new(CandidateSelectionKind.Bootstrap, true)), new(), new());
        if (relevant) Assert.Equal(expected.Id, Assert.Single(result.Contexts).Context.Id);
        else Assert.Empty(result.Contexts);
    }

    [Theory]
    [InlineData("生产环境", "开发环境", "projects/")]
    [InlineData("生产环境", "开发环境", "")]
    [InlineData("开发环境", "生产环境", "")]
    public void Explicit_environment_survives_higher_semantic_score_and_path_noise(string wanted, string other, string prefix)
    {
        var space = Guid.NewGuid();
        var paths = new Dictionary<Guid, string> { [space] = "projects/orders" };
        var query = $"{prefix}orders {wanted}请求超时";
        var expected = Context(space, "timeout.a", $"orders {wanted}请求超时为 60 秒。");
        var wrong = Context(space, "timeout.b", $"orders {other}请求超时为 30 秒。");
        var noise = Context(space, "deploy", "部署步骤");
        var tokens = ContextDepot.Application.Bootstrap.BootstrapQueryTokenizer.Tokenize(query);
        var evidence = RetrievalCandidateComposer.AnalyzeLexical([noise, wrong, expected], [], paths, query, tokens);
        var result = RetrievalCandidateComposer.Compose(new([noise, wrong, expected], [], [new(wrong, .99)], []),
            evidence, new(paths, query, new(), new(CandidateSelectionKind.Search, true)), new(), new());
        Assert.Equal([expected.Id, wrong.Id], result.Contexts.OrderByDescending(x => x.Score).Select(x => x.Context.Id));
        Assert.False(new HybridCandidateRanker().RankContexts([noise], paths[space], paths)[0].IsExactMatch);
    }

    private static BootstrapContextCandidate Context(Guid workspaceId, string key, string content) => new(
        Guid.CreateVersion7(),
        workspaceId,
        ContextKind.Decision,
        key,
        null,
        content,
        "[]",
        50,
        null,
        ContextStatus.Active,
        VerificationStatus.Unknown,
        ProvenanceTrust.Unknown,
        SourceType.Agent,
        null,
        null,
        null,
        null,
        DateTimeOffset.UtcNow,
        DateTimeOffset.UtcNow,
        "{}");

    private static BootstrapDocumentChunkCandidate Document(Guid workspaceId, Guid documentId, string path) => new(
        Guid.CreateVersion7(),
        documentId,
        workspaceId,
        0,
        path,
        path.Contains("database", StringComparison.OrdinalIgnoreCase) ? "Database" : "Storage",
        path.Contains("database", StringComparison.OrdinalIgnoreCase) ? "Storage" : "Archive",
        "PostgreSQL is the database.",
        "hash",
        DateTimeOffset.UtcNow);
}
