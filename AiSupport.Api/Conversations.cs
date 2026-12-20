using System.Collections.Concurrent;
using Microsoft.Extensions.AI;

namespace AiSupport.Api;

public class Conversation(string id)
{
    private const int MaxMessages = 20;

    public string Id { get; } = id;
    public List<ChatMessage> Messages { get; } = [];
    public PendingAction? Pending { get; set; }
    public SemaphoreSlim Lock { get; } = new(1, 1);

    public void Trim()
    {
        while (Messages.Count > MaxMessages)
            Messages.RemoveAt(0);

        // история всегда должна начинаться с сообщения пользователя,
        // иначе можно отрезать вызов инструмента от его результата
        while (Messages.Count > 0 && Messages[0].Role != ChatRole.User)
            Messages.RemoveAt(0);
    }
}

// Временная замена Redis: хранит данные в памяти одного процесса
public class ConversationStore
{
    private readonly ConcurrentDictionary<string, Conversation> _items = new();

    public Conversation? Find(string id) => _items.GetValueOrDefault(id);

    public Conversation GetOrCreate(string? id)
    {
        if (id is not null && _items.TryGetValue(id, out var existing))
            return existing;

        // id всегда создаёт сервер, клиент свой выбрать не может
        var created = new Conversation(Guid.NewGuid().ToString("N"));
        _items[created.Id] = created;
        return created;
    }
}