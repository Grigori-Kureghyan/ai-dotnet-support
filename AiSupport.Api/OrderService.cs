using System.ComponentModel;

namespace AiSupport.Api;

public class OrderService(ILogger<OrderService> logger)
{
    // Позже здесь будет EF Core
    private readonly Dictionary<int, string> _orders = new()
    {
        [1235] = "В пути, прибудет завтра",
        [1236] = "Доставлен",
        [1237] = "Собирается на складе"
    };

    [Description("Возвращает статус заказа по его номеру")]
    public string GetOrderStatus([Description("Номер заказа")] int orderId)
    {
        logger.LogInformation("Tool call: GetOrderStatus({OrderId})", orderId);
        return _orders.TryGetValue(orderId, out var status) ? status : "Заказ не найден";
    }
}