using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Domain;

public sealed class AcademyUnitTests
{
	[Fact]
	public void Constructor_ValidInputs_NormalizesCodeTaxIdNameAndTimeZone()
	{
		var unit = new AcademyUnit("  sp-01  ", "  Unidade Paulista  ", " 12.345.678/0001-95 ", " America/Sao_Paulo ");

		Assert.Equal("SP-01", unit.Code);
		Assert.Equal("Unidade Paulista", unit.Name);
		Assert.Equal("12345678000195", unit.TaxId);
		Assert.Equal("America/Sao_Paulo", unit.TimeZoneId);
		Assert.True(unit.Active);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void Constructor_EmptyCode_ThrowsDomainException(string invalidCode)
	{
		Assert.Throws<DomainException>(() =>
			new AcademyUnit(invalidCode, "Unidade Centro", "12345678000195", "America/Sao_Paulo"));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void Constructor_EmptyName_ThrowsDomainException(string invalidName)
	{
		Assert.Throws<DomainException>(() =>
			new AcademyUnit("SP-01", invalidName, "12345678000195", "America/Sao_Paulo"));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("abc-def")]
	public void Constructor_EmptyOrNonDigitTaxId_ThrowsDomainException(string invalidTaxId)
	{
		Assert.Throws<DomainException>(() =>
			new AcademyUnit("SP-01", "Unidade Centro", invalidTaxId, "America/Sao_Paulo"));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("Invalid/Timezone_Name")]
	public void Constructor_InvalidTimeZone_ThrowsDomainException(string invalidTimeZone)
	{
		Assert.Throws<DomainException>(() =>
			new AcademyUnit("SP-01", "Unidade Centro", "12345678000195", invalidTimeZone));
	}

	[Theory]
	[InlineData("America/Sao_Paulo")]
	[InlineData("America/Manaus")]
	[InlineData("America/Fortaleza")]
	public void Constructor_StandardIanaTimeZones_AcceptsCrossPlatform(string ianaTimeZone)
	{
		var unit = new AcademyUnit("BR-01", "Unidade Brasil", "12345678000195", ianaTimeZone);

		Assert.Equal(ianaTimeZone, unit.TimeZoneId);
	}

	[Fact]
	public void Update_WithExplicitUtcNow_NormalizesFieldsAndUpdatesTimestamp()
	{
		var unit = new AcademyUnit("SP-01", "Unidade Antiga", "12345678000195", "America/Sao_Paulo");
		var updatedAt = new DateTime(2026, 12, 28, 19, 30, 0, DateTimeKind.Utc);

		unit.Update("  rj-02 ", " Unidade Copacabana ", "98.765.432/0001-98", "America/Manaus", updatedAt);

		Assert.Equal("RJ-02", unit.Code);
		Assert.Equal("Unidade Copacabana", unit.Name);
		Assert.Equal("98765432000198", unit.TaxId);
		Assert.Equal("America/Manaus", unit.TimeZoneId);
		Assert.Equal(updatedAt, unit.UpdatedAt);
	}

	[Fact]
	public void GetLocalDate_DifferentTimeZone_ConvertsUtcCorrectly()
	{
		var unit = new AcademyUnit("AM-01", "Unidade Manaus", "12345678000195", "America/Manaus");
		var utcInstant = new DateTimeOffset(2026, 12, 29, 3, 30, 0, TimeSpan.Zero);

		var localDate = unit.GetLocalDate(utcInstant);

		Assert.Equal(new DateOnly(2026, 12, 28), localDate);
	}
}