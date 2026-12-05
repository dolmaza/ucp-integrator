using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Infrastructure.Orders;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class OrderPollCursorConfiguration : IEntityTypeConfiguration<OrderPollCursor>
{
    public void Configure(EntityTypeBuilder<OrderPollCursor> builder)
    {
        builder.ToTable("order_poll_cursors");
        builder.HasKey(c => c.ConnectorVersion);
        builder.Property(c => c.ConnectorVersion).ValueGeneratedNever();
        builder.Property(c => c.Cursor).HasMaxLength(1024);
    }
}
