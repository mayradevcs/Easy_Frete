namespace EasyFrete.Api.Models.Constants;

public static class DeletionRequestStatuses
{
    public const string Pending = "Pendente";
    public const string Approved = "Aprovado";
    public const string Rejected = "Recusado";
}

public static class NotificationTypes
{
    public const string PendingRegistration = "CadastroPendente";
    public const string DeletionRequest = "SolicitacaoExclusao";
    public const string DeletionApproved = "ExclusaoAprovada";
    public const string DeletionRejected = "ExclusaoRecusada";
}

public static class AdminLimits
{
    public const int MinReasonLength = 5;
    public const int MaxReasonLength = 500;
    public const int MaxNotificationsReturned = 50;
}
