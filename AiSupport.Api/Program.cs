using System.ClientModel;
using System.Text.Json.Serialization;
using AiSupport.Api;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OpenAI;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton<OrderService>();

// ---------- IChatClient: провайдер выбирается конфигом ----------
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
.UseFunctionInvocation();

var app = builder.Build();

// ---------- POST /api/tickets/classify ----------
app.MapPost("/api/tickets/classify", async (
    ClassifyRequest request, IChatClient chat, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Text))
        return Results.BadRequest("Текст обращения пустой");

    List<ChatMessage> messages =
    [
        new(ChatRole.System, Prompts.Classify),
        new(ChatRole.User, request.Text)
    ];

    var response = await chat.GetResponseAsync<TicketInfo>(messages, cancellationToken: ct);
    return Results.Ok(response.Result);
});

// ---------- POST /api/chat ----------
app.MapPost("/api/chat", async (
    ChatRequest request, IChatClient chat, OrderService orders, CancellationToken ct) =>
{
    List<ChatMessage> messages = [new(ChatRole.System, Prompts.Chat)];

    foreach (var m in request.Messages)
    {
        // Клиенту разрешены только user/assistant: system-сообщение подделать нельзя
        ChatRole? role = m.Role switch
        {
            "user" => ChatRole.User,
            "assistant" => ChatRole.Assistant,
            _ => null
        };
        if (role is null)
            return Results.BadRequest($"Недопустимая роль: {m.Role}");

        messages.Add(new(role.Value, m.Text));
    }

    var options = new ChatOptions
    {
        Tools = [AIFunctionFactory.Create(orders.GetOrderStatus, name: "GetOrderStatus")]
    };

    var response = await chat.GetResponseAsync(messages, options, ct);
    return Results.Ok(new { reply = response.Text });
});

app.Run();