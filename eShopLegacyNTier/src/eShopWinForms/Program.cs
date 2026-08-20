using eShopWinForms.Controllers;
using eShopWinForms.eShopServiceReference;
using System;
using System.ServiceModel;
using System.Windows.Forms;

namespace eShopWinForms
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Resolve the service URL from environment variable or use the default development URL
            string serviceUrl = Environment.GetEnvironmentVariable("CatalogServiceUrl")
                ?? "http://localhost:62314/CatalogService.svc";

            var binding = new BasicHttpBinding();
            var endpointAddress = new EndpointAddress(serviceUrl);

            CatalogView catalogView = new CatalogView();
            ICatalogService service = new CatalogServiceClient(binding, endpointAddress);
            CatalogController catalogController = new CatalogController(service, catalogView);

            catalogController.LoadView();
            catalogView.ShowDialog();
        }
    }
}
