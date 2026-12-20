using System.Collections.Concurrent;
using System.ComponentModel;

namespace AiSupport.Api;

public class OrderService(ILogger<OrderService> logger)
{
    private readonly ConcurrentDictionary<int, string> _orders = new()
    {
        [1235] = "В пути, прибудет завтра",
        [1236] = "Доставлен",
        [1237] = "Собирается на складе"
    };

    public string GetStatus(int orderId) =>
        _orders.GetValueOrDefault(orderId, "Заказ не найден");

    public bool CanCancel(int orderId, out string error)
    {
        error = "";
        if (!_orders.TryGetValue(orderId, out var status))
            error = "Заказ не найден.";
        else if (status == "Доставлен")
            error = "Ошибка: заказ уже доставлен, отмена невозможна. Предложи оформить возврат.";
        else if (status == "Отменён")
            error = "Заказ уже отменён.";
        return error == "";
    }

    // Единственное место, где заказ реально отменяется
    public string Cancel(int orderId)
    {
        if (!CanCancel(orderId, out var error)) return error;
        _orders[orderId] = "Отменён";
        logger.LogWarning("Order {OrderId} cancelled", orderId);
        return $"Заказ {orderId} отменён.";
    }
}

// Инструменты для модели: создаётся на каждый запрос
public class OrderTools(OrderService orders, Conversation conversation)
{
    [Description("Возвращает статус заказа по его номеру")]
    public string GetOrderStatus([Description("Номер заказа")] int orderId) =>
        orders.GetStatus(orderId);

    [Description("Запрашивает отмену заказа. Заказ НЕ отменяется сразу: клиент должен подтвердить отмену отдельной кнопкой. Доставленный заказ отменить нельзя.")]
    public string RequestOrderCancellation([Description("Номер заказа")] int orderId)
    {
        if (!orders.CanCancel(orderId, out var error))
            return error;

        conversation.Pending = new PendingAction("CancelOrder", orderId);
        return "Запрос на отмену создан. Скажи клиенту, что для отмены нужно нажать кнопку подтверждения.";
    }
}