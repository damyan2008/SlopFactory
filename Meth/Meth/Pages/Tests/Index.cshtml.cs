using Meth.Services;
using Meth.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Meth.Pages.Tests
{
    public class IndexModel(TestCatalogueService catalogue) : PageModel
    {
        [BindProperty(SupportsGet = true)]
        public string? Search { get; set; }

        public IReadOnlyList<TestSummary> Tests { get; private set; } = [];

        public async Task OnGetAsync(CancellationToken cancellationToken)
        {
            Search = string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();
            Tests = await catalogue.ListAsync(Search, cancellationToken);
        }
    }
}
