using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Execution;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.XCatalog.Core.Authorization;
using VirtoCommerce.XRecommend.Core.Models;
using VirtoCommerce.XRecommend.Core.Queries;
using VirtoCommerce.XRecommend.Data.Queries;
using Xunit;
using StoreSetting = VirtoCommerce.StoreModule.Core.ModuleConstants.Settings.General;

namespace VirtoCommerce.XRecommend.Tests.Queries;

[Trait("Category", "Unit")]
public class GetRecommendationsQueryBuilderTests
{
    private const string StoreId = "store";

    [Fact]
    public async Task Resolve_AnonymousUserAndStoreDisallowingAnonymousUsers_ThrowsUnauthorizedWithoutSendingTheQuery()
    {
        // Arrange
        var mediator = CreateMediator();
        var sut = CreateBuilder(CreateStore(allowAnonymousUsers: false));
        var context = CreateContext(mediator.Object, authenticated: false, StoreId);

        // Act
        var exception = await Assert.ThrowsAnyAsync<ExecutionError>(() => sut.InvokeResolve(context));

        // Assert
        Assert.Equal("Unauthorized", exception.Code);
        VerifyQuerySent(mediator, Times.Never());
    }

    [Fact]
    public async Task Resolve_SignedInUserAndUnknownStore_ReturnsEmptyProducts()
    {
        // Arrange
        var mediator = CreateMediator();
        var sut = CreateBuilder(store: null);
        var context = CreateContext(mediator.Object, authenticated: true, "unknown-store");

        // Act
        var (_, response) = await sut.InvokeResolve(context);

        // Assert
        Assert.Empty(response.Products);
    }

    [Fact]
    public async Task Resolve_AnonymousUserAndUnknownStore_ThrowsUnauthorizedWithoutSendingTheQuery()
    {
        // Arrange
        var mediator = CreateMediator();
        var sut = CreateBuilder(store: null);
        var context = CreateContext(mediator.Object, authenticated: false, "unknown-store");

        // Act
        var exception = await Assert.ThrowsAnyAsync<ExecutionError>(() => sut.InvokeResolve(context));

        // Assert
        Assert.Equal("Unauthorized", exception.Code);
        VerifyQuerySent(mediator, Times.Never());
    }

    [Fact]
    public async Task Resolve_AnonymousUserAndStoreAllowingAnonymousUsers_SendsTheQuery()
    {
        // Arrange
        var mediator = CreateMediator();
        var sut = CreateBuilder(CreateStore(allowAnonymousUsers: true));
        var context = CreateContext(mediator.Object, authenticated: false, StoreId);

        // Act
        await sut.InvokeResolve(context);

        // Assert
        VerifyQuerySent(mediator, Times.Once());
    }

    [Fact]
    public async Task Resolve_SignedInUserAndStoreDisallowingAnonymousUsers_SendsTheQuery()
    {
        // Arrange
        var mediator = CreateMediator();
        var sut = CreateBuilder(CreateStore(allowAnonymousUsers: false));
        var context = CreateContext(mediator.Object, authenticated: true, StoreId);

        // Act
        await sut.InvokeResolve(context);

        // Assert
        VerifyQuerySent(mediator, Times.Once());
    }

    private static Store CreateStore(bool allowAnonymousUsers)
    {
        return new Store
        {
            Id = StoreId,
            Settings =
            [
                new ObjectSettingEntry(StoreSetting.AllowAnonymousUsers)
                {
                    Value = allowAnonymousUsers,
                },
            ],
        };
    }

    private static Mock<IMediator> CreateMediator()
    {
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator
            .Setup(x => x.Send(It.IsAny<IRequest<GetRecommendationsResult>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetRecommendationsResult());

        return mediator;
    }

    private static void VerifyQuerySent(Mock<IMediator> mediator, Times times)
    {
        mediator.Verify(x => x.Send(It.IsAny<IRequest<GetRecommendationsResult>>(), It.IsAny<CancellationToken>()), times);
    }

    private static TestBuilder CreateBuilder(Store store)
    {
        var storeService = new Mock<IStoreService>();
        storeService
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(store is null ? [] : [store]);

        var currencyService = new Mock<ICurrencyService>();
        currencyService
            .Setup(x => x.GetAllCurrenciesAsync())
            .ReturnsAsync([]);

        var authorizationServices = new ServiceCollection();
        authorizationServices.AddLogging();
        authorizationServices.AddAuthorization();
        authorizationServices.AddSingleton<IAuthorizationHandler, CanAccessStoreAuthorizationHandler>();
        var authorizationService = authorizationServices.BuildServiceProvider().GetRequiredService<IAuthorizationService>();

        return new TestBuilder(authorizationService, storeService.Object, currencyService.Object);
    }

    private static ResolveFieldContext<object> CreateContext(IMediator mediator, bool authenticated, string storeId)
    {
        var services = new ServiceCollection();
        services.AddSingleton(mediator);

        var identity = authenticated ? new ClaimsIdentity("test") : new ClaimsIdentity();

        return new ResolveFieldContext<object>
        {
            RequestServices = services.BuildServiceProvider(),
            Arguments = new Dictionary<string, ArgumentValue>
            {
                ["StoreId"] = new ArgumentValue(storeId, ArgumentSource.Literal),
            },
            UserContext = new GraphQLUserContext(new ClaimsPrincipal(identity)),
        };
    }

    private sealed class TestBuilder : GetRecommendationsQueryBuilder
    {
        public TestBuilder(IAuthorizationService authorizationService, IStoreService storeService, ICurrencyService currencyService)
            : base(authorizationService, storeService, currencyService)
        {
        }

        public Task<(GetRecommendationsQuery, GetRecommendationsResult)> InvokeResolve(IResolveFieldContext<object> context)
        {
            return Resolve(context);
        }
    }
}
