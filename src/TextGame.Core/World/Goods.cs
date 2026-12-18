namespace TextGame.Core;

/// <summary>The goods in the village simulation.</summary>
public enum Good
{
    Wheat,
    Bread,
    Iron,
    Tools,

    /// <summary>Cooked wheat porridge (آش گندم): the village's second food.</summary>
    Porridge,

    /// <summary>Firewood and timber cut in the Azarkuh forest.</summary>
    Wood,

    /// <summary>Meat from hunted forest animals; food.</summary>
    Meat,

    /// <summary>Animal pelts; sold to the trader.</summary>
    Pelt,
}
