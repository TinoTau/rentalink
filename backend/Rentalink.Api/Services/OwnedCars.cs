using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.Models;

namespace Rentalink.Api.Services;

/// <summary>当前车主自己的车。别人的车和不存在的车一样返回 null（接口回 404）。</summary>
public sealed class OwnedCars(RentalinkDbContext db, AuthSession session)
{
    public async Task<Car?> FindAsync(string carId, CancellationToken cancellationToken) =>
        session.UserId is Guid ownerId
            ? await db.Cars.Include(c => c.Owner).FirstOrDefaultAsync(c => c.Id == carId && c.OwnerId == ownerId, cancellationToken)
            : null;
}
