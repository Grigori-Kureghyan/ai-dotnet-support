using Microsoft.Extensions.AI;
using Npgsql;
using Pgvector;

namespace AiSupport.Api;

public record SearchHit(string Source, string Content, double Similarity);

public class RagStore(NpgsqlDataSource db, IEmbeddingGenerator<string, Embedding<float>> embedder)
{
    public async Task<int> AddDocumentAsync(string source, string text, CancellationToken ct)
    {
        var chunks = Chunker.Split(text);
        if (chunks.Count == 0) return 0;

        // один запрос к модели на все куски сразу
        var embeddings = await embedder.GenerateAsync(chunks, cancellationToken: ct);

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        for (var i = 0; i < chunks.Count; i++)
        {
            await using var cmd = new NpgsqlCommand(
                "INSERT INTO chunks (source, content, embedding) VALUES ($1, $2, $3)", conn, tx)
            {
                Parameters =
                {
                    new() { Value = source },
                    new() { Value = chunks[i] },
                    new() { Value = new Vector(embeddings[i].Vector) }
                }
            };
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return chunks.Count;
    }

    public async Task<List<SearchHit>> SearchAsync(string query, int k, CancellationToken ct)
    {
        var queryVector = await embedder.GenerateVectorAsync(query, cancellationToken: ct);

        await using var cmd = db.CreateCommand(
            """
            SELECT source, content, 1 - (embedding <=> $1) AS similarity
            FROM chunks
            ORDER BY embedding <=> $1
            LIMIT $2
            """);
        cmd.Parameters.Add(new NpgsqlParameter { Value = new Vector(queryVector) });
        cmd.Parameters.Add(new NpgsqlParameter { Value = k });

        var hits = new List<SearchHit>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            hits.Add(new(reader.GetString(0), reader.GetString(1), reader.GetDouble(2)));

        return hits;
    }
}