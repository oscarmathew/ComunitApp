using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public abstract class BaseRepository<TEntity>(CommunityDbContext context) where TEntity : class
{
    protected CommunityDbContext Context { get; } = context;
    protected IQueryable<TEntity> ReadOnlyQuery => Context.Set<TEntity>().AsNoTracking();

    protected async Task SaveNewAsync(TEntity entity, CancellationToken cancellationToken)
    {
        Context.Set<TEntity>().Add(entity);
        await Context.SaveChangesAsync(cancellationToken);
    }
}
