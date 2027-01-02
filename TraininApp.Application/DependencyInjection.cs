using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using TraininApp.Application.Abstractions;
using TraininApp.Domain.Interfaces;
using TraininApp.Domain.Services;

namespace TraininApp.Application;

public static class DependencyInjection
{
	public static IServiceCollection AddApplication(this IServiceCollection services)
	{
		var assembly = typeof(DependencyInjection).Assembly;

		services.AddScoped<IEnrollmentDomainService, EnrollmentDomainService>();
		services.AddScoped<IWorkoutPlanDomainService, WorkoutPlanDomainService>();
		services.AddScoped<IAccessControlDomainService, AccessControlDomainService>();
		services.AddScoped<IMemberTransferDomainService, MemberTransferDomainService>();

		services.AddHandlersFromAssembly(assembly);
		services.AddValidatorsFromAssembly(assembly);

		return services;
	}

	private static IServiceCollection AddHandlersFromAssembly(this IServiceCollection services, Assembly assembly)
	{
		foreach (var type in assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false }))
		{
			foreach (var contract in type.GetInterfaces().Where(i =>
				i.IsGenericType &&
				(i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>) ||
				 i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>))))
			{
				services.AddScoped(contract, type);
			}
		}

		return services;
	}
}
