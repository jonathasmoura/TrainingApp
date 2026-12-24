using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Domain;

public sealed class MemberParQExpirationTests
{
	[Fact]
	public void IsParQValid_RespectsTwelveMonthsValidityAndLeapYear()
	{
		var member = new Member(Guid.CreateVersion7(), "João Silva", "12345678901", new DateOnly(1990, 5, 10));

		Assert.False(member.IsParQValid(new DateOnly(2024, 2, 29)));

		// Assinado em ano bissexto (29/02/2024) -> válido até 27/02/2025 e expira em 28/02/2025
		member.SignParQ(new DateTime(2024, 2, 29, 14, 0, 0, DateTimeKind.Utc));

		Assert.True(member.ParQSigned);
		Assert.Equal(new DateOnly(2025, 2, 28), member.GetParQExpirationLocalDate());
		Assert.True(member.IsParQValid(new DateOnly(2024, 2, 29)));
		Assert.True(member.IsParQValid(new DateOnly(2025, 2, 27)));
		Assert.False(member.IsParQValid(new DateOnly(2025, 2, 28)));
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_WhenParQExpired_ThrowsParQInvalidOrExpiredException()
	{
		var unit = new AcademyUnit("SP01", "Unidade SP", "11111111000111", "America/Sao_Paulo");
		var member = new Member(Guid.CreateVersion7(), "Maria Souza", "98765432100", new DateOnly(1992, 8, 20), homeUnitId: unit.Id);
		member.RenewParQ(new DateTime(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc));

		var plan = new Plan("Mensal", monthlyBaseAmount: 100m, enrollmentFee: 0m, durationMonths: 1, daysPerWeek: 5, accessScope: EPlanAccessScope.SingleUnit);
		var enrollment = new Enrollment(member.Id, plan.Id, unit.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), 100m);

		var service = new AccessControlDomainService();
		var checkInUtc = new DateTimeOffset(2026, 1, 11, 12, 0, 0, TimeSpan.Zero);

		Assert.Throws<ParQInvalidOrExpiredException>(() =>
			service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, checkInUtc));
	}
}