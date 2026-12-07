using Microsoft.AspNetCore.SignalR;
using TraininApp.Application.Interfaces;

namespace TraininApp.API.Realtime;

public sealed class SignalRPaymentNotifier(IHubContext<PaymentsHub> hubContext) : IPaymentNotifier
{
	public Task NotifyAsync(Guid eventId, Guid memberId, Guid installmentId, CancellationToken cancellationToken = default) =>
		hubContext.Clients.Group("ReceptionMonitor").SendAsync(
			"PaymentSettled",
			new { eventId, memberId, installmentId },
			cancellationToken);
}
