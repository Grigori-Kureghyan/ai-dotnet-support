using System.ClientModel;
using System.Text.Json.Serialization;
using AiSupport.Api;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OpenAI;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton<OrderService>();
builder.Services.AddSingleton<ConversationStore>();

builder.Services.AddChatClient(sp =>
{
    var ai = sp.GetRequiredService<IConfiguration>().GetSection("AI");

    return ai["Provider"] switch
    {
        "Ollama" => new OllamaApiClient(
            new Uri(ai["Ollama:Endpoint"]!), ai["Ollama:Model"]!),

        "OpenAI" => new OpenAIClient(
                new ApiKeyCredential(ai["OpenAI:ApiKey"]!),
                new OpenAIClientOptions { Endpoint = new Uri(ai["OpenAI:Endpoint"]!) })
            .GetChatClient(ai["OpenAI:Model"]!)
            .AsIChatClient(),

        var p => throw new InvalidOperationException($"Неизвестный AI-провайдер: {p}")
    };
})
.UseFunctionInvocation()
.UseLogging();   // стоит после FunctionInvocation, значит логирует каждый вызов модели

// ---------- RAG: PostgreSQL + pgvector + эмбеддинги ----------
var dsBuilder = new NpgsqlDataSourceBuilder(builder.Configuration.GetConnectionString("Rag"));
dsBuilder.UseVector();
builder.Services.AddSingleton(dsBuilder.Build());

builder.Services.AddEmbeddingGenerator<string, Embedding<float>>(sp =>
    new OllamaApiClient(
        new Uri(builder.Configuration["AI:Ollama:Endpoint"]!),
        builder.Configuration["AI:Embeddings:Model"]!));

builder.Services.AddSingleton<RagStore>();

var app = builder.Build();

var modelTimeout = TimeSpan.FromSeconds(60);

// ---------- POST /api/tickets/classify ----------
app.MapPost("/api/tickets/classify", async (
    ClassifyRequest request, IChatClient chat, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 2000)
        return Results.BadRequest("Текст обращения пустой или слишком длинный");

    List<ChatMessage> messages =
    [
        new(ChatRole.System, Prompts.Classify),
        new(ChatRole.User, request.Text)
    ];

    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
    cts.CancelAfter(modelTimeout);

    try
    {
        var response = await chat.GetResponseAsync<TicketInfo>(messages, cancellationToken: cts.Token);
        return Results.Ok(response.Result);
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
        return Results.StatusCode(StatusCodes.Status504GatewayTimeout);
    }
});

// ---------- POST /api/chat ----------
app.MapPost("/api/chat", async (
    ChatRequest request, IChatClient chat, OrderService orders,
    ConversationStore store, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 2000)
        return Results.BadRequest("Сообщение пустое или слишком длинное");

    var conv = store.GetOrCreate(request.ConversationId);

    await conv.Lock.WaitAsync(ct);   // один диалог обрабатывается одним запросом за раз
    try
    {
        conv.Pending = null;         // новое сообщение отменяет неподтверждённый запрос
        conv.Messages.Add(new(ChatRole.User, request.Text));

        var tools = new OrderTools(orders, conv);
        var options = new ChatOptions
        {
            Tools =
            [
                AIFunctionFactory.Create(tools.GetOrderStatus, name: "GetOrderStatus"),
                AIFunctionFactory.Create(tools.RequestOrderCancellation, name: "RequestOrderCancellation")
            ]
        };

        List<ChatMessage> messages = [new(ChatRole.System, Prompts.Chat), .. conv.Messages];

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(modelTimeout);

        try
        {
            var response = await chat.GetResponseAsync(messages, options, cts.Token);

            conv.Messages.AddRange(response.Messages);   // включая вызовы инструментов
            conv.Trim();

            return Results.Ok(new ChatReply(conv.Id, response.Text, conv.Pending));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            conv.Messages.RemoveAt(conv.Messages.Count - 1);   // убираем вопрос без ответа
            return Results.StatusCode(StatusCodes.Status504GatewayTimeout);
        }
    }
    finally
    {
        conv.Lock.Release();
    }
});

// ---------- POST /api/chat/{id}/confirm ----------
// Модель в этом endpoint'е не участвует вообще
app.MapPost("/api/chat/{conversationId}/confirm", async (
    string conversationId, ConfirmRequest request,
    ConversationStore store, OrderService orders, CancellationToken ct) =>
{
    var conv = store.Find(conversationId);
    if (conv is null) return Results.NotFound();

    await conv.Lock.WaitAsync(ct);
    try
    {
        if (conv.Pending is not { } pending)
            return Results.Conflict("Нет действия, ожидающего подтверждения");

        conv.Pending = null;

        var result = request.Approve
            ? orders.Cancel(pending.OrderId)
            : "Клиент отказался от отмены заказа.";

        // записываем в историю, чтобы модель знала, чем всё закончилось
        conv.Messages.Add(new(ChatRole.Assistant, result));

        return Results.Ok(new { result });
    }
    finally
    {
        conv.Lock.Release();
    }
});

// ---------- POST /api/docs ----------
app.MapPost("/api/docs", async (AddDocRequest request, RagStore rag, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Source) ||
        string.IsNullOrWhiteSpace(request.Text) ||
        request.Text.Length > 100_000)
        return Results.BadRequest("Источник или текст пустой, либо текст слишком длинный");

    var count = await rag.AddDocumentAsync(request.Source, request.Text, ct);
    return Results.Ok(new { chunks = count });
});

// ---------- GET /api/search?q=...&k=4 ----------
app.MapGet("/api/search", async (string q, int? k, RagStore rag, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(q))
        return Results.BadRequest("Пустой запрос");

    return Results.Ok(await rag.SearchAsync(q, Math.Clamp(k ?? 4, 1, 10), ct));
});

app.Run();