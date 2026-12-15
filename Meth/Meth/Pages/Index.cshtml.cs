using Meth.Services;
using Meth.ViewModels;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Meth.Pages
{
    public class IndexModel(TestCatalogueService catalogue) : PageModel
    {
        private const int TestCount = 3;

        public IReadOnlyList<TestSummary> Tests { get; private set; } = [];

        public async Task OnGetAsync(CancellationToken cancellationToken)
        {
            Tests = (await catalogue.ListAsync(cancellationToken: cancellationToken)).Take(TestCount).ToList();
        }
    }
}
