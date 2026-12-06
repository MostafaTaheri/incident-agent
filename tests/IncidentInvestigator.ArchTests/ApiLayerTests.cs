using Microsoft.AspNetCore.Mvc;
using NetArchTest.Rules;

namespace IncidentInvestigator.ArchTests;

public class ApiLayerTests
{
    private const string ApiNamespace = "IncidentInvestigator.Api";

    [Fact]
    public void Api_ShouldNot_DependOnInfrastructure()
    {
        var result = Types.InAssembly(AssemblyReference.Api).ShouldNot().HaveDependencyOn("IncidentInvestigator.Infrastructure").GetResult();
        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Api_ShouldUse_MinimalApis_NotControllers()
    {
        var result = Types.InAssembly(AssemblyReference.Api).ShouldNot().Inherit(typeof(ControllerBase)).GetResult();
        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void EndpointClasses_ShouldBeNamed_Endpoints_AndLiveInEndpointsNamespace()
    {
        foreach (var t in AssemblyReference.Api.GetTypes().Where(t => t.IsClass && t.IsAbstract && t.IsSealed && t.Name.EndsWith("Endpoints")))
            Assert.StartsWith(ApiNamespace + ".Endpoints.", t.Namespace + ".");
        foreach (var t in AssemblyReference.Api.GetTypes().Where(t => t.Namespace?.StartsWith(ApiNamespace + ".Endpoints") == true && t.IsVisible))
            Assert.EndsWith("Endpoints", t.Name);
    }

    [Fact]
    public void Requests_ShouldLiveIn_ModelsRequests_AndBeNamedRequest()
    {
        foreach (var t in AssemblyReference.Api.GetTypes().Where(t => t.Name.EndsWith("Request") && !t.IsNested))
            Assert.StartsWith(ApiNamespace + ".Models.Requests.", t.Namespace + ".");
        foreach (var t in AssemblyReference.Api.GetTypes().Where(t => t.Namespace?.StartsWith(ApiNamespace + ".Models.Requests") == true && !t.IsNested))
            Assert.EndsWith("Request", t.Name);
    }

    [Fact]
    public void Responses_ShouldLiveIn_ModelsResponses()
    {
        foreach (var t in AssemblyReference.Api.GetTypes().Where(t => t.Name.EndsWith("Response") && !t.IsNested))
            Assert.StartsWith(ApiNamespace + ".Models.Responses.", t.Namespace + ".");
    }

    [Fact]
    public void Middlewares_ShouldLiveIn_MiddlewaresNamespace()
    {
        foreach (var t in AssemblyReference.Api.GetTypes().Where(t => t.Name.EndsWith("Middleware")))
            Assert.Equal(ApiNamespace + ".Middlewares", t.Namespace);
    }
}
