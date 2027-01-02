// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

namespace SauceNAO.Infrastructure.API.Types;

internal sealed class SnaoApiResponseHeader
{
    public int Status { get; set; }
    public int UserId { get; set; }
    public int AccountType { get; set; }
    public int ShortLimit { get; set; }
    public int ShortRemaining { get; set; }
    public int LongLimit { get; set; }
    public int LongRemaining { get; set; }

    /**
        Other known properties:
        - results_requested (int)
        - index (dictionary<int, string>)
            - id (int)
            - status (int)
            - parent_id (int)
            - results (int)
        - search_depth (string)
        - minimum_similarity (double)
        - query_image_display (string)
        - query_image (string)
        - results_returned (int)
    */
}
