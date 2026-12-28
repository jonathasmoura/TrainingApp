using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Domain;

public sealed class EnrollmentExpirationTests
{
	[Fact]
	public void CloseIfExpired_WhenActiveAndEndDateBeforeLocalDate_ClosesEnrollmentAndKeepsInstallmentsIntact()
	{
		var memberId = Guid.CreateVersion7();
		var planId = Guid.CreateVersion7();
		var startDate = new DateOnly(2026, 1, 1);
		var endDate = new DateOnly(2026, 1, 31);
		var enrollment = new Enrollment(memberId, planId, startDate, endDate, 150m);
		var pendingInstallment = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, new DateOnly(2026, 1, 10), 150m);
		enrollment.Installments.Add(pendingInstallment);

		var utcNow = new DateTime(2026, 2, 1, 3, 5, 0, DateTimeKind.Utc);
		var currentLocalDate = new DateOnly(2026, 2, 1);

		var closed = enrollment.CloseIfExpired(currentLocalDate, utcNow);

		Assert.True(closed);
		Assert.Equal(EEnrollmentStatus.Closed, enrollment.Status);
		Assert.Equal(utcNow, enrollment.UpdatedAt);
		Assert.Single(enrollment.Installments);
		Assert.Equal(EInstallmentStatus.Pending, enrollment.Installments[0].Status);
	}

	[Fact]
	public void CloseIfExpired_WhenEndDateEqualsLocalDate_RemainsActive()
	{
		var enrollment = new Enrollment(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			new DateOnly(2026, 1, 1),
			new DateOnly(2026, 1, 31),
			150m);

		var utcNow = new DateTime(2026, 2, 1, 2, 59, 0, DateTimeKind.Utc);
		var currentLocalDate = new DateOnly(2026, 1, 31);

		var closed = enrollment.CloseIfExpired(currentLocalDate, utcNow);

		Assert.False(closed);
		Assert.Equal(EEnrollmentStatus.Active, enrollment.Status);
	}

	[Theory]
	[InlineData(EEnrollmentStatus.Frozen)]
	[InlineData(EEnrollmentStatus.Canceled)]
	[InlineData(EEnrollmentStatus.Closed)]
	public void CloseIfExpired_WhenNotActive_ReturnsFalseAndDoesNotMutate(EEnrollmentStatus targetStatus)
	{
		var enrollment = new Enrollment(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			new DateOnly(2026, 1, 1),
			new DateOnly(2026, 1, 31),
			150m);

		switch (targetStatus)
		{
			case EEnrollmentStatus.Frozen:
				enrollment.Freeze(new DateOnly(2026, 1, 15));
				break;
			case EEnrollmentStatus.Canceled:
				enrollment.Cancel();
				break;
			case EEnrollmentStatus.Closed:
				enrollment.Close();
				break;
		}

		var previousUpdatedAt = enrollment.UpdatedAt;
		var closed = enrollment.CloseIfExpired(new DateOnly(2026, 3, 1), new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc));

		Assert.False(closed);
		Assert.Equal(targetStatus, enrollment.Status);
		Assert.Equal(previousUpdatedAt, enrollment.UpdatedAt);
	}

	[Fact]
	public void CloseIfExpired_WhenCalledTwice_IsIdempotent()
	{
		var enrollment = new Enrollment(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			new DateOnly(2026, 1, 1),
			new DateOnly(2026, 1, 31),
			150m);

		var firstUtc = new DateTime(2026, 2, 1, 4, 0, 0, DateTimeKind.Utc);
		var secondUtc = new DateTime(2026, 2, 1, 5, 0, 0, DateTimeKind.Utc);

		var firstResult = enrollment.CloseIfExpired(new DateOnly(2026, 2, 1), firstUtc);
		var secondResult = enrollment.CloseIfExpired(new DateOnly(2026, 2, 1), secondUtc);

		Assert.True(firstResult);
		Assert.False(secondResult);
		Assert.Equal(EEnrollmentStatus.Closed, enrollment.Status);
		Assert.Equal(firstUtc, enrollment.UpdatedAt);
	}
}