using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class PaymentOutboxWriter(AcademyDbContext db) : IPaymentOutboxWriter
{
	public void AddPaymentNotification(Guid memberId, Guid installmentId) =>
		db.PaymentOutboxMessages.Add(new PaymentOutboxMessage(memberId, installmentId));
}
