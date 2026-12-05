using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Shipping.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Shipping;

namespace UcpIntegrator.Application.Shipping.Commands.SaveShippingRules;

internal sealed class SaveShippingRulesCommandHandler(IShippingRuleSetRepository repository, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<SaveShippingRulesCommand, ShippingRulesDto>
{
    public async Task<Result<ShippingRulesDto>> HandleAsync(SaveShippingRulesCommand command, CancellationToken cancellationToken)
    {
        ShippingRate[] rates = [.. command.Rates.Select(r => r.ToDomain())];
        var now = clock.GetUtcNow();

        ShippingRuleSet ruleSet;
        if (await repository.GetAsync(cancellationToken) is { } existing)
        {
            var current = existing.EnsureRevision(command.Revision);
            var replaced = current.IsSuccess ? existing.Replace(command.Currency, rates, now) : current;
            if (replaced.IsFailure)
            {
                return replaced.Error;
            }

            ruleSet = existing;
        }
        else
        {
            if (command.Revision != 0)
            {
                return ShippingRuleErrors.StaleRevision;
            }

            var created = ShippingRuleSet.Create(command.Currency, rates, now);
            if (created.IsFailure)
            {
                return created.Error;
            }

            ruleSet = created.Value;
            repository.Add(ruleSet);
        }

        var saved = await unitOfWork.SaveChangesAsync(ShippingRuleErrors.StaleRevision, cancellationToken);
        return saved.IsSuccess
            ? new ShippingRulesDto(ruleSet.Revision, ruleSet.Currency, [.. ruleSet.Rates.Select(ShippingRateDto.From)])
            : saved.Error;
    }
}
