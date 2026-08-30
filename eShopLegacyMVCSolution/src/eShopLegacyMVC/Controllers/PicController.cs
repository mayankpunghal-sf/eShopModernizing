using System;
using eShopLegacyMVC.Services;
using log4net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using System.IO;

namespace eShopLegacyMVC.Controllers
{
    public class PicController : Controller
    {
        private static readonly ILog _log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public const string GetPicRouteName = "GetPicRouteTemplate";

        private readonly ICatalogService service;
        private readonly IWebHostEnvironment env;

        public PicController(ICatalogService service, IWebHostEnvironment env)
        {
            this.service = service;
            this.env = env;
        }

        // GET: items/5/pic
        [HttpGet]
        [Route("items/{catalogItemId:int}/pic", Name = GetPicRouteName)]
        public IActionResult Index(int catalogItemId)
        {
            _log.Info($"Now loading... /items/Index?{catalogItemId}/pic");

            if (catalogItemId <= 0)
            {
                return BadRequest();
            }

            var item = service.FindCatalogItem(catalogItemId);

            if (item != null)
            {
                var webRoot = Path.Combine(env.ContentRootPath, "Pics");
                var path = Path.Combine(webRoot, item.PictureFileName);

                // Guard against path traversal (e.g. "../../appsettings.json"): the resolved
                // path must stay inside the Pics directory.
                var fullPicsRoot = Path.GetFullPath(webRoot);
                var fullPath = Path.GetFullPath(path);
                if (!fullPath.StartsWith(fullPicsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    !fullPath.StartsWith(fullPicsRoot + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(fullPath, fullPicsRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest();
                }

                if (!System.IO.File.Exists(fullPath))
                {
                    return NotFound();
                }

                string imageFileExtension = Path.GetExtension(item.PictureFileName);
                string mimetype = GetImageMimeTypeFromImageFileExtension(imageFileExtension);

                // Stream the file instead of buffering it into memory with ReadAllBytes.
                return PhysicalFile(fullPath, mimetype);
            }

            return NotFound();
        }

        private string GetImageMimeTypeFromImageFileExtension(string extension)
        {
            switch (extension)
            {
                case ".png": return "image/png";
                case ".gif": return "image/gif";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".bmp": return "image/bmp";
                case ".tiff": return "image/tiff";
                case ".wmf": return "image/wmf";
                case ".jp2": return "image/jp2";
                case ".svg": return "image/svg+xml";
                default: return "application/octet-stream";
            }
        }
    }
}
