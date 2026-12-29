using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Features.AcademyUnits;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class AcademyUnitsHandlersTests
{
	private readonly FakeAcademyUnitRepository _repository = new();
	private readonly FakeTimelineService _timelineService = new();
	private readonly FakeUnitOfWork _unitOfWork = new();
	private readonly PassThroughAcademyUnitConcurrencyService _concurrencyService = new();
	private readonly FixedTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 28, 18, 0, 0, TimeSpan.Zero));
	private readonly Guid _adminUserId = Guid.Parse("01900000-0000-7000-8000-000000000099");

	[Fact]
	public async Task CreateAcademyUnit_ValidData_NormalizesAddsLogsAuditAndCommits()
	{
		var handler = new CreateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork);
		var result = await handler.Handle(
			new CreateAcademyUnitCommand("sp-01", "Unidade Jardins", "12.345.678/0001-95", "America/Sao_Paulo", _adminUserId),
			CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.NotNull(result.Value);
		Assert.Equal("SP-01", result.Value.Code);
		Assert.Equal("Unidade Jardins", result.Value.Name);
		Assert.Equal("12345678000195", result.Value.TaxId);
		Assert.Equal("America/Sao_Paulo", result.Value.TimeZoneId);
		Assert.True(result.Value.Active);
		Assert.Single(_repository.Items);
		Assert.Contains(_timelineService.Events, e => e == $"Created:{result.Value.Id}:{_adminUserId}");
		Assert.Equal(1, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task CreateAcademyUnit_DuplicateCode_ReturnsConflictFailure()
	{
		_repository.Items.Add(new AcademyUnit("SP-01", "Existente", "99999999000199", "America/Sao_Paulo"));

		var handler = new CreateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork);
		var result = await handler.Handle(
			new CreateAcademyUnitCommand("sp-01", "Unidade Jardins", "12345678000195", "America/Sao_Paulo", _adminUserId),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.DuplicateCode", result.Error?.Code);
		Assert.Equal(0, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task CreateAcademyUnit_RaceConditionOnCodeUniqueIndex_TranslatesToDuplicateCodeFailure()
	{
		_unitOfWork.ExceptionToThrow = new UniqueConstraintViolationException("Unique violation", "IX_AcademyUnits_Code");

		var handler = new CreateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork);
		var result = await handler.Handle(
			new CreateAcademyUnitCommand("sp-01", "Unidade Jardins", "12345678000195", "America/Sao_Paulo", _adminUserId),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.DuplicateCode", result.Error?.Code);
	}

	[Fact]
	public async Task CreateAcademyUnit_DuplicateTaxId_ReturnsConflictFailure()
	{
		_repository.Items.Add(new AcademyUnit("OUTRA", "Existente", "12345678000195", "America/Sao_Paulo"));

		var handler = new CreateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork);
		var result = await handler.Handle(
			new CreateAcademyUnitCommand("sp-01", "Unidade Jardins", "12.345.678/0001-95", "America/Sao_Paulo", _adminUserId),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.DuplicateTaxId", result.Error?.Code);
		Assert.Equal(0, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task CreateAcademyUnit_InvalidTimeZone_ReturnsFailure()
	{
		var handler = new CreateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork);
		var result = await handler.Handle(
			new CreateAcademyUnitCommand("sp-01", "Unidade Jardins", "12345678000195", "Mars/Olympus_Mons", _adminUserId),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.InvalidTimeZone", result.Error?.Code);
		Assert.Equal(0, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task UpdateAcademyUnit_ValidData_UpdatesLogsAuditAndSavesWithTimeProvider()
	{
		var unit = new AcademyUnit("SP-01", "Unidade Antiga", "12345678000195", "America/Sao_Paulo");
		_repository.Items.Add(unit);

		var handler = new UpdateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork, _timeProvider);
		var result = await handler.Handle(
			new UpdateAcademyUnitCommand(unit.Id, "sp-02", "Unidade Nova", "98.765.432/0001-98", "America/Manaus", _adminUserId),
			CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.Equal("SP-02", unit.Code);
		Assert.Equal("Unidade Nova", unit.Name);
		Assert.Equal("98765432000198", unit.TaxId);
		Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, unit.UpdatedAt);
		Assert.Contains(_timelineService.Events, e => e == $"Updated:{unit.Id}:{_adminUserId}");
		Assert.Equal(1, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task UpdateAcademyUnit_NoChanges_IsIdempotentAndDoesNotDuplicateTimeline()
	{
		var unit = new AcademyUnit("SP-01", "Unidade Jardins", "12345678000195", "America/Sao_Paulo");
		_repository.Items.Add(unit);

		var handler = new UpdateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork, _timeProvider);
		var result = await handler.Handle(
			new UpdateAcademyUnitCommand(unit.Id, "sp-01", "Unidade Jardins", "12.345.678/0001-95", "America/Sao_Paulo", _adminUserId),
			CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.Null(unit.UpdatedAt);
		Assert.Empty(_timelineService.Events);
		Assert.Equal(0, _unitOfWork.SaveChangesCount);
	}
	[Fact]
	public async Task DeactivateAcademyUnit_DefaultHeadquarters_ReturnsConflictFailure()
	{
		var handler = new DeactivateAcademyUnitHandler(_repository, _timelineService, _unitOfWork, _concurrencyService, _timeProvider);
		var result = await handler.Handle(
			new DeactivateAcademyUnitCommand(AcademyUnit.DefaultHeadquartersId, _adminUserId),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.CannotDeactivateHeadquarters", result.Error?.Code);
		Assert.Equal(0, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task DeactivateAcademyUnit_AlreadyInactive_IsIdempotentAndDoesNotDuplicateTimeline()
	{
		var unit = new AcademyUnit("SP-01", "Unidade Paulista", "12345678000195", "America/Sao_Paulo");
		var previousUpdatedAt = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
		unit.Deactivate(previousUpdatedAt);
		_repository.Items.Add(unit);

		var handler = new DeactivateAcademyUnitHandler(_repository, _timelineService, _unitOfWork, _concurrencyService, _timeProvider);
		var result = await handler.Handle(new DeactivateAcademyUnitCommand(unit.Id, _adminUserId), CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.False(unit.Active);
		Assert.Equal(previousUpdatedAt, unit.UpdatedAt);
		Assert.Empty(_timelineService.Events);
		Assert.Equal(0, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task DeactivateAcademyUnit_WithActiveDependencies_ReturnsConflictFailure()
	{
		var unit = new AcademyUnit("SP-01", "Unidade Paulista", "12345678000195", "America/Sao_Paulo");
		_repository.Items.Add(unit);
		_repository.UnitsWithDependencies.Add(unit.Id);

		var handler = new DeactivateAcademyUnitHandler(_repository, _timelineService, _unitOfWork, _concurrencyService, _timeProvider);
		var result = await handler.Handle(new DeactivateAcademyUnitCommand(unit.Id, _adminUserId), CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.HasActiveDependencies", result.Error?.Code);
		Assert.True(unit.Active);
		Assert.Empty(_timelineService.Events);
	}

	[Fact]
	public async Task DeactivateAcademyUnit_NoDependencies_DeactivatesLogsAuditAtomically()
	{
		var unit = new AcademyUnit("SP-01", "Unidade Paulista", "12345678000195", "America/Sao_Paulo");
		_repository.Items.Add(unit);

		var handler = new DeactivateAcademyUnitHandler(_repository, _timelineService, _unitOfWork, _concurrencyService, _timeProvider);
		var result = await handler.Handle(new DeactivateAcademyUnitCommand(unit.Id, _adminUserId), CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.False(unit.Active);
		Assert.Contains(_timelineService.Events, e => e == $"Deactivated:{unit.Id}:{_adminUserId}");
		Assert.Equal(1, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task ActivateAcademyUnit_ConflictingActiveCode_ReturnsConflictFailure()
	{
		var inactiveUnit = new AcademyUnit("SP-01", "Unidade Antiga", "12345678000195", "America/Sao_Paulo");
		inactiveUnit.Deactivate(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));
		var activeConflict = new AcademyUnit("SP-01", "Unidade Nova", "99999999000199", "America/Sao_Paulo");
		_repository.Items.AddRange([inactiveUnit, activeConflict]);

		var handler = new ActivateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork, _timeProvider);
		var result = await handler.Handle(new ActivateAcademyUnitCommand(inactiveUnit.Id, _adminUserId), CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.DuplicateCode", result.Error?.Code);
		Assert.False(inactiveUnit.Active);
		Assert.Equal(0, _unitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task ActivateAcademyUnit_InactiveWithNoConflict_ActivatesLogsAuditAndSaves()
	{
		var unit = new AcademyUnit("SP-01", "Unidade Paulista", "12345678000195", "America/Sao_Paulo");
		unit.Deactivate(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));
		_repository.Items.Add(unit);

		var handler = new ActivateAcademyUnitCommandHandler(_repository, _timelineService, _unitOfWork, _timeProvider);
		var result = await handler.Handle(new ActivateAcademyUnitCommand(unit.Id, _adminUserId), CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.True(unit.Active);
		Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, unit.UpdatedAt);
		Assert.Contains(_timelineService.Events, e => e == $"Activated:{unit.Id}:{_adminUserId}");
		Assert.Equal(1, _unitOfWork.SaveChangesCount);
	}
	private sealed class PassThroughAcademyUnitConcurrencyService : IAcademyUnitConcurrencyService
	{
		public Task<TResult> ExecuteWithUnitLocksAsync<TResult>(
			IEnumerable<Guid> unitIds,
			Func<CancellationToken, Task<TResult>> action,
			CancellationToken cancellationToken = default)
			=> action(cancellationToken);
	}

	private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}

	private sealed class FakeUnitOfWork : IUnitOfWork
	{
		public int SaveChangesCount { get; private set; }
		public Exception? ExceptionToThrow { get; set; }

		public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
		{
			if (ExceptionToThrow is not null)
				throw ExceptionToThrow;

			SaveChangesCount++;
			return Task.FromResult(1);
		}
	}

	private sealed class FakeAcademyUnitRepository : IAcademyUnitRepository
	{
		public List<AcademyUnit> Items { get; } = [];
		public HashSet<Guid> UnitsWithDependencies { get; } = [];

		public Task<AcademyUnit?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
			=> Task.FromResult(Items.FirstOrDefault(x => x.Id == id && x.Active));

		public Task<AcademyUnit?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default)
			=> Task.FromResult(Items.FirstOrDefault(x => x.Id == id));

		public Task<IReadOnlyList<AcademyUnit>> ListActiveAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<AcademyUnit>>(Items.Where(x => x.Active).ToList());

		public Task<IReadOnlyDictionary<Guid, AcademyUnit>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyDictionary<Guid, AcademyUnit>>(Items.Where(x => ids.Contains(x.Id)).ToDictionary(x => x.Id));

		public Task<bool> ExistsActiveAsync(Guid id, CancellationToken cancellationToken = default)
			=> Task.FromResult(Items.Any(x => x.Id == id && x.Active));

		public Task<bool> ExistsCodeAsync(string normalizedCode, Guid? excludeId = null, CancellationToken cancellationToken = default)
			=> Task.FromResult(Items.Any(x => x.Active && x.Code == normalizedCode && (!excludeId.HasValue || x.Id != excludeId.Value)));

		public Task<bool> ExistsTaxIdAsync(string normalizedTaxId, Guid? excludeId = null, CancellationToken cancellationToken = default)
			=> Task.FromResult(Items.Any(x => x.Active && x.TaxId == normalizedTaxId && (!excludeId.HasValue || x.Id != excludeId.Value)));

		public Task<bool> HasActiveDependenciesAsync(Guid unitId, CancellationToken cancellationToken = default)
			=> Task.FromResult(UnitsWithDependencies.Contains(unitId));

		public Task<bool> TryDeactivateIfNoActiveDependenciesAsync(AcademyUnit unit, DateTime utcNow, CancellationToken cancellationToken = default)
		{
			if (UnitsWithDependencies.Contains(unit.Id))
				return Task.FromResult(false);

			unit.Deactivate(utcNow);
			return Task.FromResult(true);
		}

		public void Add(AcademyUnit entity) => Items.Add(entity);
		public void Update(AcademyUnit entity) { }
	}

	private sealed class FakeTimelineService : ITimelineService
	{
		public List<string> Events { get; } = [];

		public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanCreatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanUpdatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddInstallmentPaidAsync(Guid memberId, Guid installmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddUnitCheckInRegisteredAsync(Guid memberId, Guid unitId, Guid checkInId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentClosedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddParQRenewedAsync(Guid memberId, Guid memberUserId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;

		public Task<PagedResult<TimelineEntryDto>> GetMemberTimelineAsync(Guid memberId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken)
			=> throw new NotSupportedException();

		public Task<PagedResult<TimelineEntryDto>> GetProfessionalTimelineAsync(Guid professionalId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken)
			=> throw new NotSupportedException();

		public Task AddAcademyUnitCreatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
		{
			Events.Add($"Created:{unitId}:{performedByUserId}");
			return Task.CompletedTask;
		}

		public Task AddAcademyUnitUpdatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
		{
			Events.Add($"Updated:{unitId}:{performedByUserId}");
			return Task.CompletedTask;
		}

		public Task AddAcademyUnitActivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
		{
			Events.Add($"Activated:{unitId}:{performedByUserId}");
			return Task.CompletedTask;
		}

		public Task AddAcademyUnitDeactivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
		{
			Events.Add($"Deactivated:{unitId}:{performedByUserId}");
			return Task.CompletedTask;
		}

		public Task AddMemberHomeUnitTransferredAsync(Guid memberId, Guid fromUnitId, Guid toUnitId, Guid? performedByUserId, CancellationToken cancellationToken)
		{
			Events.Add($"MemberHomeUnitTransferred:{memberId}:{fromUnitId}:{toUnitId}:{performedByUserId}");
			return Task.CompletedTask;
		}
	}
}