using EasyFrete.Api.DTOs.Freight;
using EasyFrete.Api.Services.Results;

namespace EasyFrete.Api.Services.Freight;

public interface IAmazonFreightService
{
    Task<ServiceResult<CalculateAmazonFreightResponse>> CalculateAsync(
        CalculateAmazonFreightRequest request,
        CancellationToken ct = default);
}
