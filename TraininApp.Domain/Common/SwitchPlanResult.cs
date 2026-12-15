using TraininApp.Domain.Entities;

namespace TraininApp.Domain.Common;

public sealed record SwitchPlanResult(Enrollment ClosedEnrollment, Enrollment NewEnrollment);

