using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Linq.Expressions;
using System.Reflection;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Installments;
using TraininApp.Application.Features.Members;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Interfaces;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class DependencyInjectionTests
{
	private static Assembly ApplicationAssembly => typeof(IQueryHandler<,>).Assembly;

	[Fact]
	public void AddApplication_ShouldRegisterDomainServicesHandlersAndValidators_WithoutInfrastructureDependencies()
	{
		var diType = ApplicationAssembly.GetType("TraininApp.Application.DependencyInjection");
		Assert.NotNull(diType);

		var addApplicationMethod = diType.GetMethod(
			"AddApplication",
			BindingFlags.Public | BindingFlags.Static,
			binder: null,
			types: [typeof(IServiceCollection)],
			modifiers: null);
		Assert.NotNull(addApplicationMethod);

		var services = new ServiceCollection();
		addApplicationMethod.Invoke(null, [services]);

		// 1. Domain Services registrados como Scoped
		Type[] expectedDomainServices =
		[
			typeof(IEnrollmentDomainService),
			typeof(IWorkoutPlanDomainService),
			typeof(IAccessControlDomainService),
			typeof(IMemberTransferDomainService)
		];

		foreach (var domainService in expectedDomainServices)
		{
			var descriptor = Assert.Single(services, d => d.ServiceType == domainService);
			Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
		}

		// 2. Todos os ICommandHandler<,> e IQueryHandler<,> do assembly Application registrados como Scoped
		var expectedHandlerContracts = ApplicationAssembly.GetTypes()
			.Where(t => t is { IsAbstract: false, IsInterface: false })
			.SelectMany(t => t.GetInterfaces()
				.Where(i => i.IsGenericType &&
					(i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>) ||
					 i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>))))
			.ToList();

		Assert.NotEmpty(expectedHandlerContracts);
		foreach (var contract in expectedHandlerContracts)
		{
			var descriptor = Assert.Single(services, d => d.ServiceType == contract);
			Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
		}

		// 3. Validators do assembly Application registrados
		var expectedValidatorContracts = ApplicationAssembly.GetTypes()
			.Where(t => t is { IsAbstract: false, IsInterface: false })
			.SelectMany(t => t.GetInterfaces()
				.Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IValidator<>)))
			.ToList();

		Assert.NotEmpty(expectedValidatorContracts);
		foreach (var validatorContract in expectedValidatorContracts)
		{
			Assert.Contains(services, d => d.ServiceType == validatorContract);
		}

		// 4. Nenhum tipo da Infrastructure deve vazar para AddApplication
		Assert.DoesNotContain(services, d =>
			d.ServiceType.Namespace?.StartsWith("TraininApp.Infrastructure", StringComparison.Ordinal) == true ||
			d.ImplementationType?.Namespace?.StartsWith("TraininApp.Infrastructure", StringComparison.Ordinal) == true);
	}

	[Fact]
	public void AddInfrastructure_ShouldNotRegisterApplicationHandlersValidatorsOrDomainServices()
	{
		var configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["ConnectionStrings:DefaultConnection"] = "Server=(localdb)\\mssqllocaldb;Database=TraininApp_DiAudit;Trusted_Connection=True;",
				["Jwt:Key"] = "test-signing-key-with-at-least-32-characters",
				["Jwt:Issuer"] = "TraininApp.API",
				["Jwt:Audience"] = "TraininApp.Client"
			})
			.Build();

		var services = new ServiceCollection();

		TraininApp.Infrastructure.DependencyInjection.AddInfrastructure(services, configuration);

		Assert.DoesNotContain(services, d =>
			d.ServiceType.IsGenericType &&
			(d.ServiceType.GetGenericTypeDefinition() == typeof(ICommandHandler<,>) ||
			 d.ServiceType.GetGenericTypeDefinition() == typeof(IQueryHandler<,>) ||
			 d.ServiceType.GetGenericTypeDefinition() == typeof(IValidator<>)));

		Type[] domainServiceContracts =
		[
			typeof(IEnrollmentDomainService),
			typeof(IWorkoutPlanDomainService),
			typeof(IAccessControlDomainService),
			typeof(IMemberTransferDomainService)
		];

		Assert.DoesNotContain(services, d => domainServiceContracts.Contains(d.ServiceType));
	}
}