using MarkovStudio.Models;

namespace MarkovStudio.Examples;

/// <summary>
/// Built-in example chains that users can load from the UI.
/// </summary>
/// <remarks>
/// Every factory returns a new, independent chain. Further examples (customer behaviour,
/// machine reliability, website navigation, board game) are added in a later stage.
/// </remarks>
public static class ExampleChains
{
    /// <summary>Three-state weather model: Sunny, Cloudy, Rainy.</summary>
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
}
