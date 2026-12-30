namespace TraininApp.Application.Dtos;

public sealed record UnitOperationalReportDto(
	Guid UnitId,
	string UnitName,
	DateOnly FromDate,
	DateOnly ToDate,
	int ActiveMembersCount,
	int ActiveEnrollmentsCount,
	int FrozenEnrollmentsCount,
	int TotalCheckInsCount,
	int UniqueMembersCheckedInCount,
	decimal AverageDailyCheckIns,
	int InboundTransfersCount,
	int OutboundTransfersCount,
	IReadOnlyList<UnitDailyCheckInSummaryDto> DailyCheckIns,
	IReadOnlyList<UnitTransferHistoryItemDto> Transfers);

