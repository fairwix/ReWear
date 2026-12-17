using Amazon.S3;
using Amazon.S3.Model;
using Dapper;
using Microsoft.AspNetCore.Http.Features;
using ReWear;
using SkiaSharp;

const int limit = 5 * 1024 * 1024;
const string bucket = "rewear";
var builder = WebApplication.CreateBuilder(args);
var data = builder.AddStore("image");
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = limit + 65536);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = limit + 65536);
using var s3 = new AmazonS3Client(Hosting.Required("AWS_ACCESS_KEY_ID"), Hosting.Required("AWS_SECRET_ACCESS_KEY"),
    new AmazonS3Config
    {
        ServiceURL = Hosting.Required("S3_URL"), ForcePathStyle = true, AuthenticationRegion = "us-east-1",
        Timeout = TimeSpan.FromSeconds(8), MaxErrorRetry = 1
    });
var app = builder.Build();
await app.StartStore(outbox: false);

async Task<Photo?> Find(Guid id)
{
    await using var db = await data.OpenConnectionAsync();
    return await db.QuerySingleOrDefaultAsync<Photo>(
        "SELECT id,object_key,content_type,size_bytes,etag,status FROM images WHERE id=@id AND status='READY'", new { id });
}

async Task Save(Guid id, Stream stream, string mime)
{
    var key = "images/" + id;
    var size = stream.Length;
    var result = await s3.PutObjectAsync(new PutObjectRequest
    {
        BucketName = bucket, Key = key, InputStream = stream, ContentType = mime, UseChunkEncoding = false
    });
    try
    {
        await using var db = await data.OpenConnectionAsync();
        await db.ExecuteAsync("""
            INSERT INTO images(id,object_key,content_type,size_bytes,etag)
            VALUES(@id,@key,@mime,@size,@etag) ON CONFLICT(id) DO NOTHING
            """, new { id, key, mime, size, etag = result.ETag });
    }
    catch
    {
        try { await s3.DeleteObjectAsync(bucket, key); }
        catch (Exception) { app.Logger.LogWarning("Orphaned upload {ImageId}", id); }
        throw;
    }
}

var boards = new[] { "look", "stuff", "glamshop" };
for (int i = 0; i < boards.Length; i++)
{
    var id = Guid.Parse($"50000000-0000-0000-0000-{i+1:D12}");
    var file = Path.Combine(AppContext.BaseDirectory, "seed", boards[i] + ".png");
    if (File.Exists(file) && await Find(id) == null)
    {
        await using var input = File.OpenRead(file);
        await Save(id, input, "image/png");
    }
}

app.MapPost("/api/images", async (HttpContext http) =>
{
    http.Customer(admin: true);
    var invalid = new Fault(415, "INVALID_IMAGE", "Загрузите JPEG, PNG или WebP");
    var large = new Fault(413, "IMAGE_TOO_LARGE", "Максимальный размер файла 5 МБ");
    if (!http.Request.HasFormContentType) throw invalid;
    if (http.Request.ContentLength > limit + 65536) throw large;
    IFormCollection form;
    try { form = await http.Request.ReadFormAsync(); }
    catch (InvalidDataException) { throw large; }
    var file = form.Files.GetFile("file");
    if (form.Files.Count != 1 || file == null || file.Length == 0) throw invalid;
    if (file.Length > limit) throw large;
    await using var stream = file.OpenReadStream();
    using var buffer = new MemoryStream();
    await stream.CopyToAsync(buffer);
    var mime = Validate(buffer.ToArray(), invalid);
    var id = Guid.NewGuid();
    buffer.Position = 0;
    await Save(id, buffer, mime);
    return Results.Json(new { image_id = id, url = $"/media/images/{id}" }, statusCode: 201);
});

app.MapGet("/internal/images/{id:guid}", async (HttpContext http, Guid id) =>
{
    http.CheckService("CATALOG_SERVICE_KEY");
    var photo = await Find(id) ?? throw Fault.Missing();
    return new { id, photo.Status, photo.ContentType, photo.SizeBytes, url = $"/media/images/{id}" };
});

app.MapGet("/images/{id:guid}", async (HttpContext http, Guid id) =>
{
    var photo = await Find(id) ?? throw Fault.Missing();
    using var obj = await s3.GetObjectAsync(bucket, photo.ObjectKey, http.RequestAborted);
    http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    http.Response.Headers.ETag = photo.Etag;
    http.Response.Headers.XContentTypeOptions = "nosniff";
    if (http.Request.Headers.IfNoneMatch == photo.Etag) { http.Response.StatusCode = 304; return; }
    http.Response.ContentType = photo.ContentType;
    http.Response.ContentLength = photo.SizeBytes;
    await obj.ResponseStream.CopyToAsync(http.Response.Body, http.RequestAborted);
});
app.Run();

static string Validate(byte[] bytes, Fault invalid)
{
    using var input = SKData.CreateCopy(bytes);
    using var codec = SKCodec.Create(input) ?? throw invalid;
    var mime = codec.EncodedFormat switch
    {
        SKEncodedImageFormat.Jpeg => "image/jpeg",
        SKEncodedImageFormat.Png => "image/png",
        SKEncodedImageFormat.Webp => "image/webp",
        _ => throw invalid
    };
    var info = codec.Info;
    if ((long)info.Width * info.Height > 25000000 || info.Width < 1 || info.Height < 1) throw invalid;
    using var bitmap = new SKBitmap(info);
    if (codec.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success) throw invalid;
    return mime;
}

record Photo(Guid Id, string ObjectKey, string ContentType, long SizeBytes, string Etag, string Status);
