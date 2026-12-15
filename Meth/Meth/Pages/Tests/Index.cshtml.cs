using Meth.Services;
using Meth.ViewModels;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Meth.Pages.Tests
{
    public class IndexModel(TestCatalogueService catalogue) : PageModel
    {
        public IReadOnlyList<TestSummary> Tests { get; private set; } = [];

        public async Task OnGetAsync(CancellationToken cancellationToken)
        {
            Tests = await catalogue.ListAsync(cancellationToken);
        }
    }
}
