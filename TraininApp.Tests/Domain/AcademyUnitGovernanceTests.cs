using System.Reflection;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Domain;

public sealed class AcademyUnitGovernanceTests
{
	private static AcademyUnit CreateUnitWithGovernance(
		string code,
		string name,
		string taxId,
		string timeZoneId = AcademyUnit.DefaultTimeZoneId,
		TimeOnly? openingTime = null,
		TimeOnly? closingTime = null,
		int? maxSimultaneousCapacity = null,
		int defaultSessionDurationMinutes = 90)
	{
		var ctor = typeof(AcademyUnit)
			.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
			.OrderByDescending(c => c.GetParameters().Length)
			.First();

		var parameters = ctor.GetParameters();
		Assert.True(parameters.Length >= 8, "Construtor de AcademyUnit ainda não possui os parâmetros de governança operacional.");

		object?[] args =
		[
			code,
			name,
			taxId,
			timeZoneId,
			openingTime,
			closingTime,
			maxSimultaneousCapacity,
			defaultSessionDurationMinutes,
			null
		];

		try
		{
			return (AcademyUnit)ctor.Invoke(args[..parameters.Length]);
		}
		catch (TargetInvocationException ex) when (ex.InnerException is not null)
		{
			throw ex.InnerException;
		}
	}

	[Fact]
	public void AcademyUnit_WhenGovernanceParametersAreInvalid_ThrowsDomainException()
	{
		// Abertura sem fechamento
		Assert.Throws<DomainException>(() =>
			CreateUnitWithGovernance("UN-1", "Unidade 1", "11111111000191", openingTime: new TimeOnly(6, 0), closingTime: null));

		// Fechamento sem abertura
		Assert.Throws<DomainException>(() =>
			CreateUnitWithGovernance("UN-1", "Unidade 1", "11111111000191", openingTime: null, closingTime: new TimeOnly(22, 0)));

		// Abertura igual ou posterior ao fechamento
		Assert.Throws<DomainException>(() =>
			CreateUnitWithGovernance("UN-1", "Unidade 1", "11111111000191", openingTime: new TimeOnly(22, 0), closingTime: new TimeOnly(6, 0)));

		// Capacidade simultânea zero ou negativa
		Assert.Throws<DomainException>(() =>
			CreateUnitWithGovernance("UN-1", "Unidade 1", "11111111000191", maxSimultaneousCapacity: 0));

		// Duração de sessão fora da faixa válida (15..480)
		Assert.Throws<DomainException>(() =>
			CreateUnitWithGovernance("UN-1", "Unidade 1", "11111111000191", defaultSessionDurationMinutes: 10));
	}

	[Fact]
	public void IsOpenAt_EvaluatesOpeningAndClosingBoundariesInUnitLocalTimeZone()
	{
		// Horário: 06:00 às 22:00 em America/Sao_Paulo (-03:00)
		var unit = CreateUnitWithGovernance(
			"UN-SP",
			"Unidade SP",
			"11111111000191",
			"America/Sao_Paulo",
			openingTime: new TimeOnly(6, 0),
			closingTime: new TimeOnly(22, 0));

		var isOpenMethod = typeof(AcademyUnit).GetMethod("IsOpenAt", BindingFlags.Public | BindingFlags.Instance);
		Assert.NotNull(isOpenMethod);

		// 08:59 UTC => 05:59 BRT (fechada)
		Assert.False((bool)isOpenMethod.Invoke(unit, [new DateTimeOffset(2026, 7, 15, 8, 59, 0, TimeSpan.Zero)])!);
		// 09:00 UTC => 06:00 BRT (aberta - limite inclusivo)
		Assert.True((bool)isOpenMethod.Invoke(unit, [new DateTimeOffset(2026, 7, 15, 9, 0, 0, TimeSpan.Zero)])!);
		// 00:59 UTC do dia seguinte => 21:59 BRT (aberta)
		Assert.True((bool)isOpenMethod.Invoke(unit, [new DateTimeOffset(2026, 7, 16, 0, 59, 0, TimeSpan.Zero)])!);
		// 01:00 UTC do dia seguinte => 22:00 BRT (fechada - limite exclusivo)
		Assert.False((bool)isOpenMethod.Invoke(unit, [new DateTimeOffset(2026, 7, 16, 1, 0, 0, TimeSpan.Zero)])!);
	}
	[Fact]
	public void EvaluateAndCreateCheckIn_WhenUnitIsClosedOrAtMaxCapacity_ThrowsDomainException()
	{
		var unit = CreateUnitWithGovernance(
			"UN-GOV",
			"Unidade Governanca",
			"11111111000191",
			"America/Sao_Paulo",
			openingTime: new TimeOnly(6, 0),
			closingTime: new TimeOnly(22, 0),
			maxSimultaneousCapacity: 2);

		var userId = Guid.CreateVersion7();
		var member = new Member(userId, "Aluno Teste", "12345678901", new DateOnly(1995, 5, 10), homeUnitId: unit.Id);
		member.SignParQ(new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc));

		var plan = new Plan("Plano Teste", 150m, 0m, 1, 5);
		var startDate = new DateOnly(2026, 7, 1);
		var enrollment = new Enrollment(member.Id, plan.Id, unit.Id, startDate, startDate.AddMonths(1), 150m);
		var service = new AccessControlDomainService();

		var evaluateMethod = typeof(AccessControlDomainService).GetMethod("EvaluateAndCreateCheckIn", BindingFlags.Public | BindingFlags.Instance);
		Assert.NotNull(evaluateMethod);
		var parameters = evaluateMethod.GetParameters();
		Assert.True(parameters.Length >= 8, "EvaluateAndCreateCheckIn ainda não aceita activeCheckInsInWindowCount.");

		// 1. Fora do horário (05:30 BRT = 08:30 UTC) => bloqueado
		var closedUtc = new DateTimeOffset(2026, 7, 15, 8, 30, 0, TimeSpan.Zero);
		var closedEx = Assert.Throws<TargetInvocationException>(() =>
			evaluateMethod.Invoke(service, [unit, member, enrollment, plan, closedUtc, 0, null, 0]));
		Assert.IsAssignableFrom<DomainException>(closedEx.InnerException);

		// 2. Dentro do horário (10:00 BRT = 13:00 UTC), mas lotação = 2/2 => bloqueado
		var openUtc = new DateTimeOffset(2026, 7, 15, 13, 0, 0, TimeSpan.Zero);
		var fullEx = Assert.Throws<TargetInvocationException>(() =>
			evaluateMethod.Invoke(service, [unit, member, enrollment, plan, openUtc, 0, null, 2]));
		Assert.IsAssignableFrom<DomainException>(fullEx.InnerException);

		// 3. Dentro do horário e com vaga disponível (1/2) => sucesso
		var checkIn = (UnitCheckIn)evaluateMethod.Invoke(service, [unit, member, enrollment, plan, openUtc, 0, null, 1])!;
		Assert.Equal(unit.Id, checkIn.UnitId);
		Assert.Equal(member.Id, checkIn.MemberId);
	}
}
