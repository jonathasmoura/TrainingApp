using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.Enrollments;

public sealed record CancelEnrollmentRequest(string? Reason = null);
