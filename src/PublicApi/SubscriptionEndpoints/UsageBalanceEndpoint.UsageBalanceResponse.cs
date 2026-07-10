using System;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class UsageBalanceResponse : BaseResponse
{
    public UsageBalanceResponse(Guid correlationId) : base(correlationId)
    {
    }

    public UsageBalanceResponse()
    {
    }

    public ComponentUsageBalance? Balance { get; set; }
}
