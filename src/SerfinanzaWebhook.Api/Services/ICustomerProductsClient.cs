using SerfinanzaWebhook.Api.Models.External;

namespace SerfinanzaWebhook.Api.Services;

public interface ICustomerProductsClient
{
    Task<CustomerProductsResult> GetCustomerProductsAsync(int customerId, CancellationToken cancellationToken = default);
}
