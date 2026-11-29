using System.Text.Json.Serialization;

namespace EasyFrete.Api.DTOs.Admin;

public sealed record NotificationItemResponse(
    Guid Id,
    [property: JsonPropertyName("tipo")] string Type,
    [property: JsonPropertyName("titulo")] string Title,
    [property: JsonPropertyName("mensagem")] string Message,
    [property: JsonPropertyName("referenciaId")] Guid? ReferenceId,
    [property: JsonPropertyName("lida")] bool IsRead,
    [property: JsonPropertyName("criadoEm")] DateTime CreatedAt,
    [property: JsonPropertyName("lidaEm")] DateTime? ReadAt);

public sealed record NotificationsResponse(
    [property: JsonPropertyName("naoLidas")] int UnreadCount,
    [property: JsonPropertyName("itens")] IReadOnlyList<NotificationItemResponse> Items);
