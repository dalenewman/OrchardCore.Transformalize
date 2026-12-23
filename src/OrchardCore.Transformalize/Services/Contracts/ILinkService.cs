using Microsoft.AspNetCore.Html;
using TransformalizeModule.Models;

namespace TransformalizeModule.Services.Contracts {
    public interface ILinkService {
        // A missing action URL produces a link with no path.
        HtmlString Create(string contentItemId, string? actionUrl, bool everything, ReportPaging? paging = null);
    }
}
