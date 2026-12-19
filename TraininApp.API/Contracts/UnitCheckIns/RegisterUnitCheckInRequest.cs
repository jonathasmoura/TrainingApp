using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.UnitCheckIns
{
	public sealed class RegisterUnitCheckInRequest
	{
		[Required]
		public Guid MemberId { get; init; }
	}
}
