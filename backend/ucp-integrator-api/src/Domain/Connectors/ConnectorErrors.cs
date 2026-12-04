using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Connectors;

public static class ConnectorErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Connector.NotFound", "No connector has been set up yet.");

    public static readonly Error AlreadyExists =
        Error.Conflict("Connector.AlreadyExists", "This gateway already has a connector.");

    public static readonly Error NameRequired =
        Error.Validation("Connector.NameRequired", "Give the connector a name of at most 100 characters.");

    public static readonly Error VersionNotFound =
        Error.NotFound("Connector.VersionNotFound", "That connector version does not exist.");

    public static readonly Error DraftAlreadyOpen =
        Error.Conflict("Connector.DraftAlreadyOpen", "A draft is already open. Publish or discard it before starting another.");

    public static readonly Error NotADraft =
        Error.Conflict("Connector.NotADraft", "Only a draft can be changed; published versions are immutable.");

    public static readonly Error NotTested =
        Error.Conflict("Connector.NotTested", "Run a full test that passes before publishing this version.");

    public static readonly Error ManifestIncomplete =
        Error.Conflict(
            "Connector.ManifestIncomplete",
            "The connector is missing required operations or offers no payment path it can carry.");

    public static readonly Error NeverPublished =
        Error.Conflict("Connector.NeverPublished", "Only a version that was published before can be rolled back to.");

    public static readonly Error AlreadyActive =
        Error.Conflict("Connector.AlreadyActive", "That version is already the live one.");

    public static readonly Error StaleRevision =
        Error.Conflict("Connector.StaleRevision", "Someone else changed the connector. Reload and apply your edits again.");

    public static readonly Error DefinitionChangedDuringTest =
        Error.Conflict("Connector.DefinitionChangedDuringTest", "The draft changed while it was being tested. Test it again.");
}
