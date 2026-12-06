namespace IncidentInvestigator.Application.Abstractions;

public interface IBusinessValidator
{
    Task<List<Exceptions.BusinessException>> ValidateAsync();
    Task AssertValidationAsync();
}
