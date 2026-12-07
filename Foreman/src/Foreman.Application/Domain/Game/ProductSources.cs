namespace Foreman.Application.Domain.Game;

public sealed class ProductSources
{
    public SourcesSide Produced { get; set; } = new SourcesSide();

    public SourcesSide Consumed { get; set; } = new SourcesSide();
}
