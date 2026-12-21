namespace AiSupport.Api;

public enum TicketCategory { Payment, Delivery, Return, Other }

public record TicketInfo(TicketCategory Category, int Priority, string Summary);
public record ClassifyRequest(string Text);

public record ChatRequest(string? ConversationId, string Text);
public record PendingAction(string Type, int OrderId);
public record ChatReply(string ConversationId, string Reply, PendingAction? PendingAction);
public record ConfirmRequest(bool Approve);

public record AddDocRequest(string Source, string Text);