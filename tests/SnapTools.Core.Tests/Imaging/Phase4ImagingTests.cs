using Shouldly;
using SnapTools.Core.Imaging;

namespace SnapTools.Core.Tests.Imaging;

public class Phase4ImagingTests
{
    [Fact]
    public void Raw_image_file_round_trips_and_rejects_garbage()
    {
        var image = new PixelBuffer(3, 2) { SourceDpi = 144 };
        image.SetPixel(2, 1, 0xFF112233);
        var path = Path.Combine(Path.GetTempPath(), $"snaptools-test-{Guid.NewGuid():N}.raw");
        try
        {
            RawImageFile.Write(path, image);
            var back = RawImageFile.Read(path);
            back.Data.ShouldBe(image.Data);
            back.SourceDpi.ShouldBe(144);

            File.WriteAllBytes(path, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]);
            Should.Throw<InvalidDataException>(() => RawImageFile.Read(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Drop_shadow_adds_transparent_margins_and_keeps_the_image()
    {
        var image = new PixelBuffer(40, 30);
        image.Data.AsSpan().Fill(0xFF);
        var result = ImageOps.DropShadow(image, blur: 12, offsetY: 4);
        result.Width.ShouldBe(40 + 48);
        result.Height.ShouldBe(30 + 48 + 4);
        result.GetPixel(0, 0).ShouldBe(0u);                       // esquina: transparente
        result.GetPixel(24 + 20, 24 + 15).ShouldBe(0xFFFFFFFFu);   // la imagen, intacta
        (result.GetPixel(24 + 20, 24 + 30 + 6) >> 24).ShouldBeGreaterThan(0u); // sombra debajo
    }
}
