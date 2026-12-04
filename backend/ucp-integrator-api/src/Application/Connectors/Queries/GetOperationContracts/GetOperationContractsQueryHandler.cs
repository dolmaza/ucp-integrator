using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Connectors.Queries.GetOperationContracts;

/// <summary>The canonical contract as the mapping editor needs it: what each operation takes and must return.</summary>
internal sealed class GetOperationContractsQueryHandler : IQueryHandler<GetOperationContractsQuery, IReadOnlyList<OperationContractDto>>
{
    private static readonly IReadOnlyList<OperationContractDto> Contracts =
    [
        .. OperationContracts.All.Select(c => new OperationContractDto(
            c.Key,
            c.Descriptor.Port,
            c.Descriptor.Required,
            c.Descriptor.ChangesPlatformState,
            c.ResultName,
            CanonicalJson.SchemaOf(c.InputType),
            CanonicalJson.SchemaOf(c.OutputType),
            c.DefaultSampleInput)),
    ];

    public Task<Result<IReadOnlyList<OperationContractDto>>> HandleAsync(GetOperationContractsQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(Contracts));
}
