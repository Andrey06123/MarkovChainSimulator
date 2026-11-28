using MarkovStudio.Models;

namespace MarkovStudio.Examples;

/// <summary>A named example for menus.</summary>
/// <param name="Title">Menu text.</param>
/// <param name="Create">Factory returning a new, independent chain.</param>
public sealed record ExampleChain(string Title, Func<MarkovChain> Create);

/// <summary>
/// Built-in example chains that users can load from the UI. Every factory returns a new,
/// independent, valid chain. Together they cover the main structural cases: irreducible,
/// absorbing, periodic-free board walk, and chains with transient states.
/// </summary>
public static class ExampleChains
{
    /// <summary>All examples in menu order.</summary>
    public static IReadOnlyList<ExampleChain> All { get; } =
    [
        new("Weather prediction", Weather),
        new("Customer behaviour", CustomerBehaviour),
        new("Machine reliability", MachineReliability),
        new("Website navigation", WebsiteNavigation),
        new("Board game", BoardGame),
    ];

    /// <summary>Three-state weather model: Sunny, Cloudy, Rainy (irreducible, aperiodic).</summary>
    public static MarkovChain Weather()
    {
        var chain = MarkovChain.Create(
            name: "Weather prediction",
            description: "Daily weather where tomorrow depends only on today.",
            stateNames: ["Sunny", "Cloudy", "Rainy"],
            transitionMatrix: new double[,]
            {
                //  Sunny Cloudy Rainy
                { 0.70, 0.20, 0.10 },   // from Sunny
                { 0.30, 0.40, 0.30 },   // from Cloudy
                { 0.20, 0.50, 0.30 },   // from Rainy
            },
            initialDistribution: [1.0, 0.0, 0.0]);

        chain.SetStateDescription(0, "Clear sky for most of the day.");
        chain.SetStateDescription(1, "Overcast without significant rain.");
        chain.SetStateDescription(2, "Measurable precipitation.");
        return chain;
    }

    /// <summary>
    /// A shop visitor's behaviour per page view. "Left" is absorbing, so the absorption analysis
    /// answers "how many page views until the visitor leaves?".
    /// </summary>
    public static MarkovChain CustomerBehaviour()
    {
        var chain = MarkovChain.Create(
            name: "Customer behaviour",
            description: "An online shopper moves between browsing, showing interest and buying until they leave the site.",
            stateNames: ["Browsing", "Interested", "Purchasing", "Left"],
            transitionMatrix: new double[,]
            {
                // Browsing Interested Purchasing Left
                { 0.50, 0.30, 0.00, 0.20 },   // Browsing
                { 0.20, 0.30, 0.30, 0.20 },   // Interested
                { 0.40, 0.00, 0.10, 0.50 },   // Purchasing (some keep shopping)
                { 0.00, 0.00, 0.00, 1.00 },   // Left (absorbing)
            },
            initialDistribution: [1.0, 0.0, 0.0, 0.0]);

        chain.SetStateDescription(0, "Looking around without a specific product in mind.");
        chain.SetStateDescription(1, "Viewing product details or comparing items.");
        chain.SetStateDescription(2, "Adding to the basket and paying.");
        chain.SetStateDescription(3, "The visitor has left the site.");
        return chain;
    }

    /// <summary>
    /// Daily condition of a machine with preventive and corrective repair (irreducible): the
    /// stationary distribution gives the long-run availability.
    /// </summary>
    public static MarkovChain MachineReliability()
    {
        var chain = MarkovChain.Create(
            name: "Machine reliability",
            description: "A production machine's condition at the start of each day, including maintenance.",
            stateNames: ["Working", "Degraded", "Failed", "Repaired"],
            transitionMatrix: new double[,]
            {
                // Working Degraded Failed Repaired
                { 0.90, 0.08, 0.02, 0.00 },   // Working
                { 0.00, 0.80, 0.15, 0.05 },   // Degraded (preventive repair possible)
                { 0.00, 0.00, 0.40, 0.60 },   // Failed (repair takes time)
                { 0.95, 0.05, 0.00, 0.00 },   // Repaired
            },
            initialDistribution: [1.0, 0.0, 0.0, 0.0]);

        chain.SetStateDescription(0, "Operating normally.");
        chain.SetStateDescription(1, "Operating with reduced performance; wear detected.");
        chain.SetStateDescription(2, "Out of service.");
        chain.SetStateDescription(3, "Just returned to service after maintenance.");
        return chain;
    }

    /// <summary>
    /// Page-to-page navigation of a web shop; "Exit" is absorbing, Checkout is the conversion page.
    /// Use hitting times to find the probability of reaching Checkout before leaving.
    /// </summary>
    public static MarkovChain WebsiteNavigation()
    {
        var chain = MarkovChain.Create(
            name: "Website navigation",
            description: "Clicks between the pages of a web shop until the visitor exits.",
            stateNames: ["Home", "Catalogue", "Product page", "Cart", "Checkout", "Exit"],
            transitionMatrix: new double[,]
            {
                // Home Catalogue Product Cart Checkout Exit
                { 0.10, 0.50, 0.10, 0.00, 0.00, 0.30 },   // Home
                { 0.15, 0.20, 0.50, 0.00, 0.00, 0.15 },   // Catalogue
                { 0.05, 0.30, 0.10, 0.35, 0.00, 0.20 },   // Product page
                { 0.00, 0.20, 0.10, 0.10, 0.45, 0.15 },   // Cart
                { 0.20, 0.00, 0.00, 0.00, 0.00, 0.80 },   // Checkout
                { 0.00, 0.00, 0.00, 0.00, 0.00, 1.00 },   // Exit (absorbing)
            },
            initialDistribution: [0.7, 0.2, 0.1, 0.0, 0.0, 0.0]);

        chain.SetStateDescription(0, "Landing page.");
        chain.SetStateDescription(1, "Product listing.");
        chain.SetStateDescription(2, "A single product's details.");
        chain.SetStateDescription(3, "Shopping cart.");
        chain.SetStateDescription(4, "Order completed.");
        chain.SetStateDescription(5, "The visitor closed the site.");
        return chain;
    }

    /// <summary>
    /// A small race game on squares 0…9 played with a three-sided die (1, 2 or 3 with equal probability).
    /// Landing on square 3 is a shortcut to 6; landing on 7 slides back to 2. Moves past the finish
    /// stop on it. Squares 3 and 7 are never occupied, so they are not states. "Finish" is absorbing;
    /// the absorption analysis gives the expected number of turns to finish.
    /// </summary>
    public static MarkovChain BoardGame()
    {
        const int finish = 9;
        var redirect = new Dictionary<int, int> { [3] = 6, [7] = 2 };
        var squares = Enumerable.Range(0, finish + 1).Where(s => !redirect.ContainsKey(s)).ToList();
        int n = squares.Count;

        var matrix = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            int square = squares[i];
            if (square == finish)
            {
                matrix[i, i] = 1;
                continue;
            }
            for (int roll = 1; roll <= 3; roll++)
            {
                int target = Math.Min(square + roll, finish);
                if (redirect.TryGetValue(target, out int jump)) target = jump;
                matrix[i, squares.IndexOf(target)] += 1.0 / 3.0;
            }
        }

        string Name(int square) => square switch { 0 => "Start", finish => "Finish", _ => $"Square {square}" };
        var chain = MarkovChain.Create(
            name: "Board game",
            description: "Race from Start to Finish with a 3-sided die. Square 3 is a shortcut to 6; square 7 slides back to 2.",
            stateNames: squares.Select(Name).ToList(),
            transitionMatrix: matrix,
            initialDistribution: Enumerable.Range(0, n).Select(i => i == 0 ? 1.0 : 0.0).ToList());

        chain.SetStateDescription(squares.IndexOf(6), "Also reached via the shortcut on square 3.");
        chain.SetStateDescription(squares.IndexOf(2), "Also reached by sliding back from square 7.");
        chain.SetStateDescription(n - 1, "Game over (absorbing).");
        return chain;
    }
}
