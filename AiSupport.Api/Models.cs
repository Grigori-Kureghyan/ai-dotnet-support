namespace AiSupport.Api;

public enum TicketCategory { Payment, Delivery, Return, Other }

public record TicketInfo(TicketCategory Category, int Priority, string Summary);

public record ClassifyRequest(string Text);

public record ChatMessageDto(string Role, string Text);

public record ChatRequest(List<ChatMessageDto> Messages);