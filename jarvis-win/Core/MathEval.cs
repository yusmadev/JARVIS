namespace Jarvis.Core;

/// <summary>
/// Évalue une expression mathématique écrite simplement — « x^2 - 2x + 1 »,
/// « sin(x)/2 » — pour tracer une courbe sur le tableau. Un analyseur
/// récursif suffit : pas de code exécuté, seulement des nombres.
/// </summary>
public static class MathEval
{
    public static Func<double, double> Compile(string expression)
    {
        var parser = new Parser(expression ?? "");
        Func<double, double> function = parser.Parse();
        if (!parser.AtEnd)
        {
            throw new FormatException("expression incomprise après « " +
                                      parser.Rest.Trim() + " »");
        }
        return function;
    }

    private sealed class Parser(string text)
    {
        private int _index;

        public bool AtEnd => _index >= text.Length;

        public string Rest => text[_index..];

        public Func<double, double> Parse()
        {
            Func<double, double> value = Sum();
            return value;
        }

        private Func<double, double> Sum()
        {
            Func<double, double> left = Product();
            while (true)
            {
                Skip();
                if (Peek('+'))
                {
                    Func<double, double> before = left;
                    Func<double, double> right = Product();
                    left = x => before(x) + right(x);
                }
                else if (Peek('-'))
                {
                    Func<double, double> before = left;
                    Func<double, double> right = Product();
                    left = x => before(x) - right(x);
                }
                else
                {
                    return left;
                }
            }
        }

        private Func<double, double> Product()
        {
            Func<double, double> left = Unary();
            while (true)
            {
                Skip();
                if (Peek('*'))
                {
                    Func<double, double> before = left;
                    Func<double, double> right = Unary();
                    left = x => before(x) * right(x);
                }
                else if (Peek('/'))
                {
                    Func<double, double> before = left;
                    Func<double, double> right = Unary();
                    left = x => before(x) / right(x);
                }
                else if (StartsImplicit())
                {
                    // « 2x », « 3 sin(x) » : la multiplication va de soi.
                    Func<double, double> before = left;
                    Func<double, double> right = Unary();
                    left = x => before(x) * right(x);
                }
                else
                {
                    return left;
                }
            }
        }

        private bool StartsImplicit()
        {
            if (AtEnd)
            {
                return false;
            }
            char c = text[_index];
            return char.IsLetter(c) || c == '(';
        }

        /// <summary>
        /// La puissance lie plus fort que le signe : « -x^2 » vaut -(x²), pas
        /// (-x)². L'exposant, lui, peut porter un signe (« 2^-3 ») et
        /// s'enchaîne à droite (« 2^3^2 » = 2^9).
        /// </summary>
        private Func<double, double> Power()
        {
            Func<double, double> left = Primary();
            Skip();
            if (Peek('^'))
            {
                Func<double, double> before = left;
                Func<double, double> right = Unary();
                left = x => Math.Pow(before(x), right(x));
            }
            return left;
        }

        private Func<double, double> Unary()
        {
            Skip();
            if (Peek('-'))
            {
                Func<double, double> value = Unary();
                return x => -value(x);
            }
            if (Peek('+'))
            {
                return Unary();
            }
            return Power();
        }

        private Func<double, double> Primary()
        {
            Skip();
            if (AtEnd)
            {
                throw new FormatException("expression vide");
            }
            if (Peek('('))
            {
                Func<double, double> inner = Sum();
                Skip();
                if (!Peek(')'))
                {
                    throw new FormatException("parenthèse non fermée");
                }
                return inner;
            }
            char c = text[_index];
            if (char.IsDigit(c) || c == '.')
            {
                int start = _index;
                while (_index < text.Length && (char.IsDigit(text[_index]) || text[_index] == '.'))
                {
                    _index++;
                }
                double number = double.Parse(text[start.._index],
                    System.Globalization.CultureInfo.InvariantCulture);
                return _ => number;
            }
            if (char.IsLetter(c))
            {
                int start = _index;
                while (_index < text.Length && char.IsLetter(text[_index]))
                {
                    _index++;
                }
                string name = text[start.._index].ToLowerInvariant();
                Skip();
                if (Peek('(') && name is not ("x" or "pi" or "e"))
                {
                    Func<double, double> argument = Sum();
                    Skip();
                    if (!Peek(')'))
                    {
                        throw new FormatException("parenthèse non fermée");
                    }
                    return Function(name, argument);
                }
                return name switch
                {
                    "x" => value => value,
                    "pi" => _ => Math.PI,
                    "e" => _ => Math.E,
                    _ => throw new FormatException("mot inconnu : « " + name + " »"),
                };
            }
            throw new FormatException("caractère inattendu : « " + c + " »");
        }

        private static Func<double, double> Function(string name, Func<double, double> argument)
        {
            return name switch
            {
                "sin" => x => Math.Sin(argument(x)),
                "cos" => x => Math.Cos(argument(x)),
                "tan" => x => Math.Tan(argument(x)),
                "sqrt" => x => Math.Sqrt(argument(x)),
                "abs" => x => Math.Abs(argument(x)),
                "ln" => x => Math.Log(argument(x)),
                "log" => x => Math.Log10(argument(x)),
                "exp" => x => Math.Exp(argument(x)),
                _ => throw new FormatException("fonction inconnue : « " + name + " »"),
            };
        }

        private void Skip()
        {
            while (_index < text.Length && char.IsWhiteSpace(text[_index]))
            {
                _index++;
            }
        }

        private bool Peek(char c)
        {
            if (!AtEnd && text[_index] == c)
            {
                _index++;
                return true;
            }
            return false;
        }
    }
}
