using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace InfrastructureControlCenter.API.Hubs;

[Authorize]
public sealed class InfrastructureHub : Hub
{
    public async Task JoinOrganizationGroup(string organizationId)
    {
        if (Guid.TryParse(organizationId, out _))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"org:{organizationId}");
        }
    }
}
