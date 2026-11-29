using EasyFrete.Api.DTOs.Freight;
using EasyFrete.Api.Services.Results;

namespace EasyFrete.Api.Services.Freight;

public interface IMagaluFreightService
{
    Task<ServiceResult<CalculateMagaluFreightResponse>> CalculateAsync(
        CalculateMagaluFreightRequest request,
        CancellationToken ct = default);
}
