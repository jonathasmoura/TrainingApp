using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Reports;

public sealed record UnitOperationalReportResponse(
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
	IReadOnlyList<UnitDailyCheckInSummaryResponse> DailyCheckIns,
	IReadOnlyList<UnitTransferHistoryItemResponse> Transfers);
