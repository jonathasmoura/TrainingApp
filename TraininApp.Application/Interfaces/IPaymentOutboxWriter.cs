namespace TraininApp.Application.Interfaces;

public interface IPaymentOutboxWriter
{
	void AddPaymentNotification(Guid memberId, Guid installmentId);
}
