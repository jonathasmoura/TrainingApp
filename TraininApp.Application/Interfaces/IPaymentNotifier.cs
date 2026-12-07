namespace TraininApp.Application.Interfaces;

public interface IPaymentNotifier
{
	Task NotifyAsync(Guid eventId, Guid memberId, Guid installmentId, CancellationToken cancellationToken = default);
}

