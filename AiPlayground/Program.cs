using System.ComponentModel;
using System.Text;
using Microsoft.Extensions.AI;
using OllamaSharp;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

// ---------- Клиент ----------
IChatClient client = new ChatClientBuilder(new OllamaApiClient(new Uri("http://localhost:11434"), "qwen2.5:7b"))
    .UseFunctionInvocation()
    .Build();

// ---------- 1. Структурированный вывод ----------
Console.WriteLine("=== Классификация обращения ===");

string[] tickets =
[
    "Не могу оплатить заказ уже второй день, карта отклоняется!",
    "Заказ задерживается на два дня.",
    "Хочу вернуть товар, который мне не подошёл.",
    "Какие способы оплаты вы принимаете?"
];

const string instructions = """
        Ты специалист службы поддержки интернет-магазина.
        Классифицируй обращение клиента.
        Критерии Priority:
        5 — клиент не может оплатить или получить заказ;
        4 — существенная проблема с существующим заказом;
        3 — возврат или обмен товара;
        2 — незначительная проблема или уточнение по заказу;
        1 — общий информационный вопрос.
        Category выбери строго из:
        Оплата, Доставка, Возврат, Другое.
        Summary — краткое описание проблемы на русском языке.
    """;

foreach (var ticket in tickets)
{
    List<ChatMessage> messages =
    [
        new(ChatRole.System, instructions),
        new(ChatRole.User, ticket)
    ];

    var result = await client.GetResponseAsync<TicketInfo>(messages);

    Console.WriteLine($"Обращение: {ticket}");
    Console.WriteLine(result.Result);
    Console.WriteLine();
}

// ---------- 2. Чат с инструментами ----------
Console.WriteLine("=== Чат (пустая строка — выход) ===");

var options = new ChatOptions
{
    Tools = [AIFunctionFactory.Create(GetOrderStatus, name: "GetOrderStatus"), AIFunctionFactory.Create(CancelOrder, name: "CancelOrder")]
};

List<ChatMessage> history =
[
    new(ChatRole.System, "Ты помощник интернет-магазина. Отвечай кратко.")
];

while (true)
{
    Console.Write("> ");
    var input = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(input)) break;

    history.Add(new(ChatRole.User, input));

    var sb = new StringBuilder();
    await foreach (var update in client.GetStreamingResponseAsync(history, options))
    {
        foreach (var content in update.Contents)
        {
            if (content is FunctionCallContent call)
            {
                var args1 = string.Join(", ", call.Arguments!.Select(a => $"{a.Key}={a.Value}"));
                Console.WriteLine($"[модель просит вызвать {call.Name}({args1})]");
            }
        }

        Console.Write(update.Text);
        sb.Append(update.Text);
    }
    history.Add(new(ChatRole.Assistant, sb.ToString()));
    Console.WriteLine();
}

// ---------- Инструменты (локальные функции) ----------
[Description("Возвращает статус заказа по его номеру")]
static string GetOrderStatus([Description("Номер заказа")] int orderId)
{
    Console.WriteLine($"\n[вызван GetOrderStatus({orderId})]");
    return orderId % 2 == 0 ? "Доставлен" : "В пути, прибудет завтра";
}

[Description("Отменяет заказ. Доставленный заказ отменить нельзя.")]
static string CancelOrder([Description("Номер заказа")] int orderId)
{
    Console.WriteLine($"\n[вызван CancelOrder({orderId})]");
    return orderId % 2 == 0
        ? "Ошибка: заказ уже доставлен, отмена невозможна. Предложите оформить возврат."
        : "Заказ успешно отменён.";
}

// ---------- Типы — всегда в конце файла ----------
record TicketInfo(string Category, int Priority, string Summary);