using System;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Flow.Launcher.Core.Plugin;
using Flow.Launcher.Infrastructure.UserSettings;
using Flow.Launcher.Plugin;
using Flow.Launcher.ViewModel;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test
{
    [TestFixture]
    [NonParallelizable]
    internal class ResultViewModelPreviewTest
    {
        [TestCase("{\"title\":\"Test\",\"preview\":null}")]
        [TestCase("{\"title\":\"Test\"}")]
        public void GivenMissingOrNullPreview_WhenLoadingPreview_ThenResultIconIsUsed(string json)
        {
            var result = JsonSerializer.Deserialize<JsonRPCResult>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            result.IcoPath = $"https://example.invalid/{Guid.NewGuid():N}.png";
            result.SubTitle = "Fallback description";
            var image = new DrawingImage();
            var api = new Mock<IPublicAPI>();
            api.Setup(x => x.LoadImageAsync(result.IcoPathAbsolute, true, true))
                .Returns(new ValueTask<ImageSource>(image));
            var apiProperty = typeof(App).GetProperty(nameof(App.API));
            var previousApi = App.API;

            try
            {
                apiProperty.SetValue(null, api.Object);
                var viewModel = new ResultViewModel(result, new Settings());

                Assert.That(viewModel.ShowPreviewImage, Is.EqualTo(Visibility.Visible));
                Assert.That(viewModel.UseBigThumbnail, Is.False);
                Assert.That(viewModel.PreviewDescription, Is.EqualTo("Fallback description"));
                viewModel.LoadPreviewImage();
                Assert.That(viewModel.PreviewImage, Is.SameAs(image));
                api.Verify(x => x.LoadImageAsync(result.IcoPathAbsolute, true, true), Times.Once);
            }
            finally
            {
                apiProperty.SetValue(null, previousApi);
            }
        }

        [Test]
        public void GivenNullPreview_WhenResultHasIconDelegate_ThenDelegateIsUsed()
        {
            var image = new DrawingImage();
            var result = new Result { Preview = null, Icon = () => image };
            var viewModel = new ResultViewModel(result, new Settings());

            viewModel.LoadPreviewImage();

            Assert.That(viewModel.PreviewImage, Is.SameAs(image));
        }

        [Test]
        public void GivenCustomPreview_WhenLoadingPreview_ThenPreviewImageIsUsed()
        {
            var iconPath = $"https://example.invalid/{Guid.NewGuid():N}.png";
            var previewPath = $"https://example.invalid/{Guid.NewGuid():N}.png";
            var result = new Result
            {
                IcoPath = iconPath,
                Preview = new Result.PreviewInfo { PreviewImagePath = previewPath, IsMedia = true }
            };
            var image = new DrawingImage();
            var api = new Mock<IPublicAPI>();
            api.Setup(x => x.LoadImageAsync(previewPath, true, true))
                .Returns(new ValueTask<ImageSource>(image));
            var apiProperty = typeof(App).GetProperty(nameof(App.API));
            var previousApi = App.API;

            try
            {
                apiProperty.SetValue(null, api.Object);
                var viewModel = new ResultViewModel(result, new Settings());

                Assert.That(viewModel.ShowPreviewImage, Is.EqualTo(Visibility.Visible));
                Assert.That(viewModel.UseBigThumbnail, Is.True);
                viewModel.LoadPreviewImage();
                Assert.That(viewModel.PreviewImage, Is.SameAs(image));
                api.Verify(x => x.LoadImageAsync(previewPath, true, true), Times.Once);
            }
            finally
            {
                apiProperty.SetValue(null, previousApi);
            }
        }
    }
}
