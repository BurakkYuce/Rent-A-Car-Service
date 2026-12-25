using RentACar.Application.Authorization;
using RentACar.Application.Common;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;

namespace RentACar.Application.Vehicles;

public sealed record VehiclePhotoContent(byte[] Bytes, string ContentType);

/// <summary>
/// Araç fotoğraf galerisi iş mantığı (PR-3). Okuma guard'ı `VehicleService.GetAsync` ile BİREBİR aynı
/// (PermissionGuard YOK, yalnız BranchScope) — public site (PR-4) bu okuma yollarını doğrudan reuse
/// edebilir (PublicTenantContext.Role=null → BranchScope.EffectiveFilter Unrestricted döner, doğrulandı).
/// Yazma guard'ı `VehicleService.DeleteAsync` ile aynı (PermissionGuard.Require(OperationsWrite) + BranchScope).
/// </summary>
public sealed class VehiclePhotoService(
    IVehiclePhotoRepository repository, IVehicleRepository vehicles, ICurrentUser currentUser)
{
    private const long MaxBytes = 2 * 1024 * 1024; // 2 MB
    private const int MaxPhotos = 20;

    private async Task<Vehicle> RequireVehicleAsync(Guid vehicleId, CancellationToken ct)
    {
        var v = await vehicles.FindAsync(vehicleId, ct) ?? throw new ValidationException("Araç bulunamadı.");
        BranchScope.RequireInScope(currentUser, v.SubeId, v.Sube);
        return v;
    }

    public async Task<IReadOnlyList<VehiclePhotoMeta>> ListMetaAsync(Guid vehicleId, CancellationToken ct = default)
    {
        await RequireVehicleAsync(vehicleId, ct);
        return await repository.ListMetaAsync(vehicleId, ct);
    }

    /// <summary>PR-11: verilen araçlardan hangilerinin fotoğrafı var (TEK sorgu). Yayın kapısı ve
    /// personel hazırlık paneli bunu kullanır. Guard deseni <see cref="ListMetaAsync"/>'ten farklı
    /// olarak araç-başına <c>RequireVehicleAsync</c> ÇAĞIRMAZ — girdi zaten kapsam içi okunmuş bir
    /// araç listesinden gelir ve tek tek doğrulamak N+1'i geri getirirdi; sonuç yalnız "fotosu var mı"
    /// bilgisidir (içerik değil) ve tenant sınırı RLS ile zaten kapalıdır.</summary>
    public Task<HashSet<Guid>> ListVehicleIdsWithPhotoAsync(
        IReadOnlyCollection<Guid> vehicleIds, CancellationToken ct = default)
        => repository.ListVehicleIdsWithPhotoAsync(vehicleIds, ct);

    /// <summary>Photo ids of many vehicles in one query. No guard, for the same reason as <see cref="ListVehicleIdsWithPhotoAsync"/>.</summary>
    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> ListIdsByVehicleAsync(
        IReadOnlyCollection<Guid> vehicleIds, CancellationToken ct = default)
        => repository.ListIdsByVehicleAsync(vehicleIds, ct);

    public async Task<VehiclePhotoContent?> GetBytesAsync(Guid vehicleId, Guid photoId, CancellationToken ct = default)
    {
        await RequireVehicleAsync(vehicleId, ct);
        var p = await repository.FindAsync(vehicleId, photoId, ct);
        return p is null ? null : new VehiclePhotoContent(p.Bytes, p.ContentType);
    }

    /// <summary>PR-4: public-site serve ucu — VehicleId/BranchScope YOK (public ziyaretçi Operatör değil,
    /// RLS zaten TEK gerçek sınır). İç RentACar.Web tarafı bunu KULLANMAZ, `GetBytesAsync` aynen kalır.</summary>
    public async Task<VehiclePhotoContent?> GetPublicAsync(Guid photoId, CancellationToken ct = default)
    {
        var p = await repository.FindByIdAsync(photoId, ct);
        return p is null ? null : new VehiclePhotoContent(p.Bytes, p.ContentType);
    }

    /// <summary>PR-4: public-site thumb serve ucu — <see cref="GetPublicAsync"/> ile aynı guard'sız desen.</summary>
    public async Task<VehiclePhotoContent?> GetPublicThumbAsync(Guid photoId, CancellationToken ct = default)
        => await repository.FindThumbBytesAsync(photoId, ct) is { Length: > 0 } thumb
            ? new VehiclePhotoContent(thumb, Jpeg)
            : await GetPublicAsync(photoId, ct);

    /// <summary>Medium size for the public site. A photo uploaded before the column existed gets its medium size here, once.</summary>
    public async Task<VehiclePhotoContent?> GetPublicMediumAsync(Guid photoId, CancellationToken ct = default)
    {
        if (await repository.FindMediumBytesAsync(photoId, ct) is { Length: > 0 } stored) return new VehiclePhotoContent(stored, Jpeg);
        if (await GetPublicAsync(photoId, ct) is not { } original) return null;
        if (CreateMedium(original.Bytes) is not { } medium) return original;
        await repository.SetMediumBytesAsync(photoId, medium, ct);
        return new VehiclePhotoContent(medium, Jpeg);
    }

    private const string Jpeg = "image/jpeg";

    private static byte[]? CreateMedium(byte[] original) => ImageProcessing.TryCreateThumbnail(original, maxEdge: 1000, quality: 72);

    /// <summary>ThumbBytes yoksa (üretim başarısız olmuştu) tam boya düşer — serve ucu her zaman bir şey döner.</summary>
    public async Task<VehiclePhotoContent?> GetThumbAsync(Guid vehicleId, Guid photoId, CancellationToken ct = default)
    {
        await RequireVehicleAsync(vehicleId, ct);
        var p = await repository.FindAsync(vehicleId, photoId, ct);
        if (p is null) return null;
        return p.ThumbBytes is { Length: > 0 }
            ? new VehiclePhotoContent(p.ThumbBytes, "image/jpeg")
            : new VehiclePhotoContent(p.Bytes, p.ContentType);
    }

    public async Task AddAsync(Guid vehicleId, byte[] bytes, CancellationToken ct = default)
    {
        PermissionGuard.Require(currentUser, Permission.OperationsWrite);
        await RequireVehicleAsync(vehicleId, ct);

        var kind = ImageValidation.Detect(bytes);
        if (kind == ImageKind.Unknown)
            throw new ValidationException(ImageValidation.UnsupportedType);
        if (bytes.Length > MaxBytes)
            throw new ValidationException("Fotoğraf en fazla 2 MB olabilir.");
        if (await repository.CountAsync(vehicleId, ct) >= MaxPhotos)
            throw new ValidationException($"Araç başına en fazla {MaxPhotos} fotoğraf yüklenebilir.");

        var thumb = ImageProcessing.TryCreateThumbnail(bytes); // başarısızsa null — upload yine de tamamlanır

        // Yukarıdaki sayım hızlı ret içindir; bağlayıcı sınır repo'da araç satırı kilidi altında (yarış penceresi yok).
        var added = await repository.AddAsync(new VehiclePhoto
        {
            VehicleId = vehicleId,
            Bytes = bytes,
            ContentType = ImageValidation.ContentType(kind),
            ThumbBytes = thumb,
            MediumBytes = CreateMedium(bytes)
        }, MaxPhotos, ct);
        if (!added)
            throw new ValidationException($"Araç başına en fazla {MaxPhotos} fotoğraf yüklenebilir.");
    }

    public async Task DeleteAsync(Guid vehicleId, Guid photoId, CancellationToken ct = default)
    {
        PermissionGuard.Require(currentUser, Permission.OperationsWrite);
        await RequireVehicleAsync(vehicleId, ct);
        await repository.DeleteAsync(vehicleId, photoId, ct);
    }

    public async Task MoveAsync(Guid vehicleId, Guid photoId, int direction, CancellationToken ct = default)
    {
        PermissionGuard.Require(currentUser, Permission.OperationsWrite);
        await RequireVehicleAsync(vehicleId, ct);
        await repository.MoveAsync(vehicleId, photoId, direction, ct);
    }
}
