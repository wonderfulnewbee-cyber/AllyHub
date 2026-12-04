using System;

namespace AllyHub
{
    internal static class CheckMain
    {
        [STAThread]
        private static int Main()
        {
            try
            {
                CatalogChecks.Run();
                Console.WriteLine("PASS Catalog");
                MergeChecks.Run();
                Console.WriteLine("PASS Steam/local identity merge");
                DeviceChecks.Run();
                Console.WriteLine("PASS Device");
                StoreChecks.Run();
                Console.WriteLine("PASS UserStore");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }
    }
}
