using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class WorkoutPlanDomainServiceTests
{
	private readonly WorkoutPlanDomainService _service = new();

	[Fact]
	public void ValidatePrescription_WhenParQSignedAndLicenseValidBeyondStartDate_Succeeds()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var member = new Member(Guid.CreateVersion7(), "Aluno Apto", "12345678909", new DateOnly(1995, 5, 10));
		member.SignParQ(DateTime.UtcNow);

		var professional = new Professional(Guid.CreateVersion7(), "Prof Ativo", "98765432100", "CREF-123456", startDate.AddDays(30), "Musculação");

		var exception = Record.Exception(() => _service.ValidatePrescription(member, professional, startDate));
		Assert.Null(exception);
	}

	[Fact]
	public void ValidatePrescription_WhenLicenseExpiresOnExactStartDate_Succeeds()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var member = new Member(Guid.CreateVersion7(), "Aluno Borda", "12345678909", new DateOnly(1995, 5, 10));
		member.SignParQ(DateTime.UtcNow);

		var professional = new Professional(Guid.CreateVersion7(), "Prof Borda", "98765432100", "CREF-123456", startDate, "Musculação");

		var exception = Record.Exception(() => _service.ValidatePrescription(member, professional, startDate));
		Assert.Null(exception);
	}

	[Fact]
	public void ValidatePrescription_WhenParQIsNotSigned_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var member = new Member(Guid.CreateVersion7(), "Aluno Sem ParQ", "12345678909", new DateOnly(1995, 5, 10));
		var professional = new Professional(Guid.CreateVersion7(), "Prof Ativo", "98765432100", "CREF-123456", startDate.AddDays(30), "Musculação");

		Assert.Throws<DomainException>(() => _service.ValidatePrescription(member, professional, startDate));
	}

	[Fact]
	public void ValidatePrescription_WhenProfessionalIsInactive_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var member = new Member(Guid.CreateVersion7(), "Aluno Apto", "12345678909", new DateOnly(1995, 5, 10));
		member.SignParQ(DateTime.UtcNow);

		var professional = new Professional(Guid.CreateVersion7(), "Prof Inativo", "98765432100", "CREF-123456", startDate.AddDays(30), "Musculação");
		professional.Update("Prof Inativo", startDate.AddDays(30), EProfessionalStatus.Inactive, "Musculação");

		Assert.Throws<DomainException>(() => _service.ValidatePrescription(member, professional, startDate));
	}

	[Fact]
	public void ValidatePrescription_WhenProfessionalLicenseExpiredBeforeStartDate_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var member = new Member(Guid.CreateVersion7(), "Aluno Apto", "12345678909", new DateOnly(1995, 5, 10));
		member.SignParQ(DateTime.UtcNow);

		var professional = new Professional(Guid.CreateVersion7(), "Prof Vencido", "98765432100", "CREF-123456", startDate.AddDays(-1), "Musculação");

		Assert.Throws<DomainException>(() => _service.ValidatePrescription(member, professional, startDate));
	}
}
