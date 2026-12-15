using Meth.Services;
using Meth.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Meth.Pages.Tests
{
    public class DetailsModel(TestCatalogueService catalogue) : PageModel
    {
        public TestSummary Test { get; private set; } = null!;

        public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
        {
            var test = await catalogue.FindAsync(id, cancellationToken);
            if (test is null)
            {
                return NotFound();
            }

            Test = test;
            return Page();
        }
    }
}
