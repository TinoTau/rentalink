using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rentalink.Api.Models;

namespace Rentalink.Api.Data;

public class RentalinkDbContext(DbContextOptions<RentalinkDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Car> Cars => Set<Car>();
    public DbSet<CarDocument> CarDocuments => Set<CarDocument>();
    public DbSet<CarPhoto> CarPhotos => Set<CarPhoto>();
    public DbSet<Handover> Handovers => Set<Handover>();
    public DbSet<TourCapture> TourCaptures => Set<TourCapture>();
    public DbSet<Renter> Renters => Set<Renter>();
    public DbSet<RenterLicence> RenterLicences => Set<RenterLicence>();
    public DbSet<RentalRequest> RentalRequests => Set<RentalRequest>();
    public DbSet<RenterRecord> RenterRecords => Set<RenterRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasIndex(x => x.Username).IsUnique();
            entity.Property(x => x.Username).HasMaxLength(50);
            entity.Property(x => x.Name).HasMaxLength(100);
        });

        modelBuilder.Entity<Car>(entity =>
        {
            entity.ToTable("cars");
            entity.Property(x => x.Id).HasMaxLength(40);
            entity.HasOne(x => x.Owner).WithMany(x => x.Cars).HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.Json(x => x.Pickups);
            entity.Json(x => x.Returns);
            entity.Json(x => x.Rules);
            entity.Json(x => x.RulesEn);
            entity.Json(x => x.Insurance);
            entity.Json(x => x.TourNodes);
            entity.Json(x => x.TourWarnings);
            entity.Json(x => x.SpinWarnings);
            entity.Json(x => x.SpinError);
            entity.Json(x => x.TourError);
        });

        modelBuilder.Entity<CarDocument>(entity =>
        {
            entity.ToTable("car_documents");
            entity.HasIndex(x => new { x.OwnerId, x.CarId, x.Kind });
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Car>().WithMany().HasForeignKey(x => x.CarId).OnDelete(DeleteBehavior.Cascade);
            entity.Json(x => x.Fields);
            entity.Json(x => x.Error);
        });

        modelBuilder.Entity<CarPhoto>(entity =>
        {
            entity.ToTable("car_photos");
            entity.HasIndex(x => new { x.CarId, x.HandoverId, x.Stage, x.Angle });
            entity.HasOne<Car>().WithMany().HasForeignKey(x => x.CarId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Handover>().WithMany().HasForeignKey(x => x.HandoverId).OnDelete(DeleteBehavior.Cascade);
            entity.Json(x => x.Readings);
            entity.Json(x => x.Reason);
        });

        modelBuilder.Entity<Handover>(entity =>
        {
            entity.ToTable("handovers");
            entity.HasOne(x => x.Car).WithMany().HasForeignKey(x => x.CarId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Renter>(entity =>
        {
            entity.ToTable("renters");
            entity.HasIndex(x => x.Dob);
            entity.HasMany(x => x.Licences).WithOne().HasForeignKey(x => x.RenterId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RenterLicence>(entity =>
        {
            entity.ToTable("renter_licences");
            entity.HasIndex(x => x.LicenceKey).IsUnique();
        });

        modelBuilder.Entity<RentalRequest>(entity =>
        {
            entity.ToTable("rental_requests");
            entity.HasOne(x => x.Car).WithMany().HasForeignKey(x => x.CarId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Renter).WithMany().HasForeignKey(x => x.RenterId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(x => new { x.CarId, x.Status });
            entity.HasIndex(x => x.Reference).IsUnique();
            entity.Property(x => x.Total).HasPrecision(10, 2);
            entity.Json(x => x.Intent);
            entity.Json(x => x.Licence);
            entity.Json(x => x.LicenceError);
            entity.Json(x => x.Checks);
            entity.Json(x => x.LicenceFiles);
        });

        modelBuilder.Entity<RenterRecord>(entity =>
        {
            entity.ToTable("renter_records");
            entity.HasOne(x => x.Renter).WithMany().HasForeignKey(x => x.RenterId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.RenterId);
        });

        modelBuilder.Entity<TourCapture>(entity =>
        {
            entity.ToTable("tour_captures");
            entity.HasIndex(x => x.CarId);
            entity.HasOne<Car>().WithMany().HasForeignKey(x => x.CarId).OnDelete(DeleteBehavior.Cascade);
            entity.Json(x => x.Problems);
            entity.Json(x => x.Chosen);
            entity.Json(x => x.Error);
        });

        // 表名之外，列名一律 snake_case（与 Trailink 一致），不逐个手写。
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(SnakeCase(property.Name));
            }
        }
    }

    private static string SnakeCase(string name)
    {
        var text = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0)
            {
                text.Append('_');
            }

            text.Append(char.ToLowerInvariant(name[i]));
        }

        return text.ToString();
    }
}

internal static class JsonColumns
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>存成 jsonb 列。地点、规则、保单要点、漫游机位这类只整体读写的结构用它，不拆表。</summary>
    public static void Json<TEntity, TValue>(this EntityTypeBuilder<TEntity> entity, System.Linq.Expressions.Expression<Func<TEntity, TValue>> property)
        where TEntity : class
    {
        entity.Property(property)
            .HasColumnType("jsonb")
            .HasConversion(
                value => JsonSerializer.Serialize(value, Options),
                text => JsonSerializer.Deserialize<TValue>(text, Options)!,
                new ValueComparer<TValue>(
                    (a, b) => JsonSerializer.Serialize(a, Options) == JsonSerializer.Serialize(b, Options),
                    value => JsonSerializer.Serialize(value, Options).GetHashCode(),
                    value => JsonSerializer.Deserialize<TValue>(JsonSerializer.Serialize(value, Options), Options)!));
    }
}
