using System.Globalization;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Services;

namespace BMPatel.Infrastructure.Seed;

public record DemoQuestion(string Subject, string Chapter, Difficulty Difficulty, Language Language, string Text, string[] Options, string Correct, string Explanation);

/// <summary>
/// Practice questions whose answers are calculated here, never typed in by hand. They exist only to demonstrate the system.
/// </summary>
public static class DemoQuestions
{
    private static string F(double v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);

    public static List<DemoQuestion> Build()
    {
        var list = new List<DemoQuestion>();
        var rng = new SeededRandom(20260601);
        void Add(string sub, string ch, Difficulty d, string text, double answer, string unit, string why, double[] wrong, Language lang = Language.English)
        {
            string W(double v) => unit == "" ? $"${F(v)}$" : $"${F(v)}\\,{unit}$";
            var opts = new List<string> { W(answer) };
            foreach (var w in wrong) { var s = W(w); if (!opts.Contains(s) && opts.Count < 4) opts.Add(s); }
            for (var k = 2; opts.Count < 4; k++) { var s = W(answer * k + k); if (!opts.Contains(s)) opts.Add(s); }
            var arr = opts.ToArray(); rng.Shuffle(arr);
            list.Add(new(sub, ch, d, lang, text, arr, "ABCD"[Array.IndexOf(arr, W(answer))].ToString(), why));
        }
        const Difficulty E = Difficulty.Easy, M = Difficulty.Medium, H = Difficulty.Hard;
        for (var i = 0; i < 12; i++)
        {
            // ---------- Physics ----------
            int a = 2 + i % 6, t = 3 + i, m = 2 + i, u = 5 + i, q = i + 1;
            Add("PHY", "PHY11-02", E, $"A body starts from rest and moves with a uniform acceleration of ${a}\\,m/s^2$. What is its speed after ${t}\\,s$?", a * t, "m/s", $"$v = u + at = 0 + {a}\\times {t} = {a * t}\\,m/s$", [0.5 * a * t * t, a + t, a * t / 2.0, a * t + a]);
            Add("PHY", "PHY11-02", M, $"A car moving at ${u}\\,m/s$ accelerates at ${a}\\,m/s^2$ for ${t}\\,s$. How far does it travel in this time?", u * t + 0.5 * a * t * t, "m", $"$s = ut + \\frac{{1}}{{2}}at^2 = {F(u * t + 0.5 * a * t * t)}\\,m$", [u * t, u * t + a * t * t, 0.5 * a * t * t, (u + a) * t]);
            Add("PHY", "PHY11-04", E, $"A net force of ${m * a}\\,N$ acts on a body of mass ${m}\\,kg$. What is the acceleration of the body?", a, "m/s^2", $"$a = \\frac{{F}}{{m}} = \\frac{{{m * a}}}{{{m}}} = {a}\\,m/s^2$", [m * a * m, m + a, a + 1, a / 2.0]);
            Add("PHY", "PHY11-05", M, $"What is the kinetic energy of a body of mass ${2 * m}\\,kg$ moving at ${u}\\,m/s$?", m * u * u, "J", $"$K = \\frac{{1}}{{2}}mv^2 = {m * u * u}\\,J$", [2 * m * u * u, m * u, 2 * m * u, m * u * u / 2.0]);
            Add("PHY", "PHY11-05", E, $"A constant force of ${10 + q}\\,N$ moves a body ${t}\\,m$ in the direction of the force. Find the work done.", (10 + q) * t, "J", $"$W = Fd = {(10 + q) * t}\\,J$", [10 + q + t, (10 + q) * t / 2.0, (10 + q) * t * 2, (10 + q) * t * t]);
            Add("PHY", "PHY11-13", M, $"A spring of force constant ${100 * q}\\,N/m$ is stretched by ${0.1 * (1 + i % 4):0.0}\\,m$. Find the energy stored in it.", 0.5 * 100 * q * Math.Pow(0.1 * (1 + i % 4), 2), "J", $"$U = \\frac{{1}}{{2}}kx^2 = {F(0.5 * 100 * q * Math.Pow(0.1 * (1 + i % 4), 2))}\\,J$", [100 * q * 0.1 * (1 + i % 4), 100 * q * Math.Pow(0.1 * (1 + i % 4), 2), 0.25 * 100 * q * Math.Pow(0.1 * (1 + i % 4), 2), 50 * q]);
            Add("PHY", "PHY12-03", E, $"A current of ${a}\\,A$ flows through a resistor of ${t * 2}\\,\\Omega$. What is the potential difference across it?", a * t * 2, "V", $"$V = IR = {a * t * 2}\\,V$", [t * 2.0 / a, a + t * 2, a * a * t * 2, a * t]);
            Add("PHY", "PHY12-03", M, $"Two resistors of ${3 * q}\\,\\Omega$ and ${6 * q}\\,\\Omega$ are connected in parallel. Find the equivalent resistance.", 2 * q, "\\Omega", $"$R = \\frac{{R_1R_2}}{{R_1+R_2}} = {2 * q}\\,\\Omega$", [9 * q, 4.5 * q, 18 * q, 3 * q]);
            Add("PHY", "PHY12-03", M, $"Find the electric power used by a ${10 * q}\\,\\Omega$ resistor that carries ${a}\\,A$.", a * a * 10 * q, "W", $"$P = I^2R = {a * a * 10 * q}\\,W$", [a * 10 * q, 10.0 * q / a, a * a * 5 * q, a * 100 * q]);
            Add("PHY", "PHY12-02", M, $"A capacitor of ${2 * q}\\,\\mu F$ is charged to ${10 * a}\\,V$. What charge does it store?", 2 * q * 10 * a, "\\mu C", $"$Q = CV = {2 * q * 10 * a}\\,\\mu C$", [q * 10 * a, 10.0 * a / (2 * q), q * 100 * a * a, 2 * q + 10 * a]);
            Add("PHY", "PHY12-09", H, $"A convex lens has a focal length of ${10 * q}\\,cm$. An object is placed ${30 * q}\\,cm$ from it. How far from the lens does the image form?", 15 * q, "cm", $"$\\frac{{1}}{{v}} = \\frac{{1}}{{f}} - \\frac{{1}}{{u}}$, so $v = {15 * q}\\,cm$", [7.5 * q, 20 * q, 30 * q, 10 * q]);
            Add("PHY", "PHY12-12", H, $"In the Bohr model of hydrogen, the radius of the first orbit is $r_0$. The radius of orbit number ${q + 1}$ is $k\\,r_0$. Find $k$.", (q + 1) * (q + 1), "", $"$r_n = n^2r_0$, so $k = {(q + 1) * (q + 1)}$", [q + 1, 2 * (q + 1), Math.Pow(q + 1, 3), 1.0 / (q + 1)]);
            // ---------- Chemistry ----------
            (string f, double mm)[] mol = [("H2O", 18), ("CO2", 44), ("NaOH", 40), ("CaCO3", 100), ("NH3", 17), ("CH4", 16), ("SO2", 64), ("HNO3", 63), ("KOH", 56), ("O2", 32), ("N2", 28), ("MgO", 40)];
            var (f, mm) = mol[i]; double n = 0.5 * (1 + i % 5);
            Add("CHE", "CHE11-01", E, $"How many moles are present in ${F(mm * n)}\\,g$ of $\\ce{{{f}}}$? (Molar mass $= {F(mm)}\\,g/mol$)", n, "mol", $"$n = \\frac{{{F(mm * n)}}}{{{F(mm)}}} = {F(n)}\\,mol$", [n * 2, n + 1, n / 2, mm * n]);
            Add("CHE", "CHE11-01", M, $"What is the mass of ${F(n + 1)}\\,mol$ of $\\ce{{{f}}}$? (Molar mass $= {F(mm)}\\,g/mol$)", mm * (n + 1), "g", $"$m = nM = {F(mm * (n + 1))}\\,g$", [mm, mm * n, mm / (n + 1), mm + n]);
            Add("CHE", "CHE11-01", M, $"${F(0.5 * q)}\\,mol$ of a solute is dissolved to make ${F(0.25 * (1 + i % 4))}\\,L$ of solution. Find the molarity.", 0.5 * q / (0.25 * (1 + i % 4)), "mol/L", $"$M = \\frac{{n}}{{V}} = {F(0.5 * q / (0.25 * (1 + i % 4)))}\\,mol/L$", [0.5 * q * 0.25 * (1 + i % 4), 0.5 * q, 0.25 * q / (0.25 * (1 + i % 4)), q + 1]);
            Add("CHE", "CHE11-06", E, $"What is the pH of a solution in which $[\\ce{{H+}}] = 1\\times10^{{-{1 + i}}}\\,mol/L$ at $25^{{\\circ}}C$?", 1 + i, "", $"$pH = -\\log[\\ce{{H+}}] = {1 + i}$", [13 - i, 14 + i, 2 + i, -(1 + i)]);
            Add("CHE", "CHE11-06", M, $"The pH of a solution at $25^{{\\circ}}C$ is ${1 + i}$. What is its pOH? ($pK_w = 14$)", 13 - i, "", $"$pOH = 14 - pH = {13 - i}$", [1 + i, 14 + i, 7, 15 - i, 12 - i]);
            Add("CHE", "CHE12-03", M, $"The rate constant of a first-order reaction is ${F(0.0693 * q)}\\,s^{{-1}}$. Find its half-life. (Use $0.693$)", 0.693 / (0.0693 * q), "s", $"$t_{{1/2}} = \\frac{{0.693}}{{k}} = {F(0.693 / (0.0693 * q))}\\,s$", [0.0693 * q, 1 / (0.0693 * q), 20.0 / q, 5.0 / q]);
            Add("CHE", "CHE12-03", H, $"A first-order reaction has a half-life of ${5 * q}\\,min$. After ${15 * q}\\,min$, what percentage of the reactant is left?", 12.5, "\\%", "Three half-lives pass, so $100 \\times (\\frac{1}{2})^3 = 12.5\\,\\%$ is left", [25, 33.3, 6.25]);
            Add("CHE", "CHE12-01", M, $"${a}\\,mol$ of a non-volatile solute is mixed with ${a * (3 + i)}\\,mol$ of water. What is the mole fraction of the solute?", 1.0 / (4 + i), "", $"$x = \\frac{{{a}}}{{{a}+{a * (3 + i)}}} = {F(1.0 / (4 + i))}$", [1.0 / (3 + i), (3.0 + i) / (4 + i), 1.0 / (5 + i)]);
            Add("CHE", "CHE12-01", M, $"${F(0.2 * q)}\\,mol$ of glucose is dissolved in ${F(0.5)}\\,kg$ of water. Find the molality of the solution.", 0.4 * q, "mol/kg", $"$m = \\frac{{{F(0.2 * q)}}}{{0.5}} = {F(0.4 * q)}\\,mol/kg$", [0.1 * q, 0.2 * q, 0.8 * q, 2 * q]);
            Add("CHE", "CHE11-05", H, $"${q}\\,mol$ of an ideal gas is at $27^{{\\circ}}C$ in a ${F(24.63)}\\,L$ vessel. Find the pressure. ($R = 0.0821\\,L\\,atm\\,K^{{-1}}mol^{{-1}}$, $T = 300\\,K$)", q, "atm", $"$P = \\frac{{nRT}}{{V}} = {q}\\,atm$", [2 * q, q + 0.5, 0.09 * q, q * 11]);
            Add("CHE", "CHE12-02", E, $"The standard electrode potentials are $E^{{\\circ}}_{{cathode}} = {F(0.34 + 0.1 * i)}\\,V$ and $E^{{\\circ}}_{{anode}} = -0.76\\,V$. Find $E^{{\\circ}}_{{cell}}$.", 1.1 + 0.1 * i, "V", $"$E^{{\\circ}}_{{cell}} = E_{{cathode}} - E_{{anode}} = {F(1.1 + 0.1 * i)}\\,V$", [Math.Abs(0.34 + 0.1 * i - 0.76), 0.34 + 0.1 * i, -(1.1 + 0.1 * i), 0.76]);
            Add("CHE", "CHE11-02", E, $"An atom has atomic number ${10 + q}$ and mass number ${22 + 2 * q}$. How many neutrons does it have?", 12 + q, "", $"Neutrons $= {22 + 2 * q} - {10 + q} = {12 + q}$", [10 + q, 22 + 2 * q, 32 + 3 * q, 11 + q]);
            // ---------- Mathematics ----------
            int k = 2 + i % 5, p = 2 + i;
            Add("MAT", "MAT12-05", E, $"Find the value of $\\frac{{d}}{{dx}}({k}x^{{{3 + i % 3}}})$ at $x = {1 + i % 3}$.", k * (3 + i % 3) * Math.Pow(1 + i % 3, 2 + i % 3), "", $"$\\frac{{d}}{{dx}} = {k * (3 + i % 3)}x^{{{2 + i % 3}}}$", [k * Math.Pow(1 + i % 3, 3 + i % 3), k * (3 + i % 3), k + 3 + i, k * (3 + i % 3) * Math.Pow(1 + i % 3, 3 + i % 3) + 1]);
            Add("MAT", "MAT12-07", M, $"Evaluate $\\int_0^{{{p}}} {2 * k}x\\,dx$.", k * p * p, "", $"$[{k}x^2]_0^{{{p}}} = {k * p * p}$", [2 * k * p, 2 * k * p * p, k * p, k * p * p + p]);
            Add("MAT", "MAT12-04", M, $"Find the value of the determinant with rows $({p}, {k})$ and $({k + 1}, {p + 2})$.", p * (p + 2) - k * (k + 1), "", $"${p}\\times{p + 2} - {k}\\times{k + 1} = {p * (p + 2) - k * (k + 1)}$", [p * (p + 2) + k * (k + 1), p * (k + 1) - k * (p + 2), p + p + 2 - k, p * (p + 2)]);
            Add("MAT", "MAT11-08", E, $"The first term of an arithmetic progression is ${p}$ and the common difference is ${k}$. Find term number ${10 + i}$.", p + (9 + i) * k, "", $"$a_n = a + (n-1)d = {p + (9 + i) * k}$", [p + (10 + i) * k, p + (8 + i) * k, p * (9 + i) + k, (10 + i) * k]);
            Add("MAT", "MAT11-08", M, $"Find the sum of the first ${5 + i}$ terms of the progression ${p}, {p + k}, {p + 2 * k}, \\ldots$", (5 + i) * (2 * p + (4 + i) * k) / 2.0, "", $"$S_n = \\frac{{n}}{{2}}[2a+(n-1)d] = {F((5 + i) * (2 * p + (4 + i) * k) / 2.0)}$", [(5 + i) * (p + (4 + i) * k), (5 + i) * p, (5 + i) * (2 * p + (5 + i) * k) / 2.0, p + (4 + i) * k]);
            Add("MAT", "MAT11-06", E, $"In how many ways can 2 students be chosen from ${4 + i}$ students?", (4 + i) * (3 + i) / 2.0, "", $"$^{{{4 + i}}}C_2 = {(4 + i) * (3 + i) / 2}$", [(4 + i) * (3 + i), 2 * (4 + i), Math.Pow(4 + i, 2), (4 + i) * (3 + i) / 2.0 + 1]);
            Add("MAT", "MAT11-04", M, $"Find the modulus of the complex number ${3 * q} + {4 * q}i$.", 5 * q, "", $"$\\sqrt{{{9 * q * q}+{16 * q * q}}} = {5 * q}$", [7 * q, 25 * q * q, q, 12 * q]);
            Add("MAT", "MAT11-09", E, $"Find the slope of the line through $(1, {k})$ and $({1 + q}, {k + q * p})$.", p, "", $"$\\frac{{{q * p}}}{{{q}}} = {p}$", [1.0 / p, -p, q, p + 1]);
            Add("MAT", "MAT12-10", M, $"Find the dot product of $({p}, 2, 1)$ and $({k}, 3, {q})$.", p * k + 6 + q, "", $"${p}\\times{k} + 2\\times3 + 1\\times{q} = {p * k + 6 + q}$", [p * k + 6, p + k + 6 + q, p * k + 5 + q, p * k * 6 * q]);
            Add("MAT", "MAT12-13", H, $"A bag has ${3 + i}$ red and ${5}$ blue balls. Two balls are drawn together. The number of ways to get one ball of each colour is", (3 + i) * 5, "", $"${3 + i}\\times5 = {(3 + i) * 5}$", [8 + i, (8 + i) * (7 + i) / 2.0, (3 + i) * (2 + i) / 2.0, 10]);
            Add("MAT", "MAT11-12", H, $"Evaluate $\\lim_{{x \\to {p}}} \\frac{{x^2 - {p * p}}}{{x - {p}}}$.", 2 * p, "", $"$x + {p}$ tends to ${2 * p}$", [p, p * p, 0, 2 * p + 1]);
            // ---------- Biology ----------
            Add("BIO", "BIO12-05", M, $"A double-stranded DNA sample has {20 + q}% adenine. By Chargaff's rule, what percentage of it is guanine?", 30 - q, "\\%", $"$A = T = {20 + q}\\%$, so $G = \\frac{{100 - {2 * (20 + q)}}}{{2}} = {30 - q}\\%$", [20 + q, 60 - 2 * q, 40 + 2 * q, 80 - q]);
            Add("BIO", "BIO12-09", E, $"Starting from one DNA molecule, how many copies are present after ${3 + i}$ cycles of PCR, if every cycle doubles the DNA?", Math.Pow(2, 3 + i), "", $"$2^{{{3 + i}}} = {F(Math.Pow(2, 3 + i))}$", [2 * (3 + i), Math.Pow(3 + i, 2), Math.Pow(2, 2 + i), Math.Pow(2, 4 + i)]);
            Add("BIO", "BIO12-05", E, $"How many amino acids are coded by a reading frame of ${30 * q}$ nucleotides, not counting a stop codon?", 10 * q, "", $"$\\frac{{{30 * q}}}{{3}} = {10 * q}$", [30 * q, 15 * q, 90 * q, 10 * q + 3]);
            Add("BIO", "BIO12-04", E, $"A cross between two heterozygous tall pea plants (Tt) gives ${40 * q}$ offspring. If the exact 3 : 1 ratio appears, how many are dwarf?", 10 * q, "", $"$\\frac{{1}}{{4}}\\times{40 * q} = {10 * q}$", [30 * q, 20 * q, 40 * q, 13 * q]);
            Add("BIO", "BIO12-04", M, $"A dihybrid cross (RrYy × RrYy) gives ${160 * q}$ seeds in the exact 9 : 3 : 3 : 1 ratio. How many seeds show both recessive traits?", 10 * q, "", $"$\\frac{{1}}{{16}}\\times{160 * q} = {10 * q}$", [90 * q, 30 * q, 40 * q, 16 * q]);
            Add("BIO", "BIO12-04", M, $"A test cross of a heterozygous plant (Aa × aa) gives ${50 * q}$ offspring in the exact expected ratio. How many show the recessive trait?", 25 * q, "", $"$\\frac{{1}}{{2}}\\times{50 * q} = {25 * q}$", [50 * q, 12.5 * q, 37.5 * q, 10 * q]);
            Add("BIO", "BIO12-06", H, $"In a population at Hardy–Weinberg equilibrium, the frequency of the recessive allele is ${F(0.05 * q)}$. What is the frequency of homozygous recessive individuals?", Math.Pow(0.05 * q, 2), "", $"$q^2 = {F(Math.Pow(0.05 * q, 2))}$", [0.05 * q, 2 * 0.05 * q * (1 - 0.05 * q), Math.Pow(1 - 0.05 * q, 2), 1 - 0.05 * q]);
            Add("BIO", "BIO12-06", H, $"In a population at Hardy–Weinberg equilibrium, $p = {F(0.95 - 0.04 * i)}$ for one of two alleles. What is the frequency of heterozygotes?", 2 * (0.95 - 0.04 * i) * (0.05 + 0.04 * i), "", $"$2pq = {F(2 * (0.95 - 0.04 * i) * (0.05 + 0.04 * i))}$", [(0.95 - 0.04 * i) * (0.05 + 0.04 * i), Math.Pow(0.95 - 0.04 * i, 2), Math.Pow(0.05 + 0.04 * i, 2)]);
            Add("BIO", "BIO12-12", M, $"Producers of an ecosystem hold ${1000 * q}\\,kJ$ of energy. By the 10% law, how much is available to primary consumers?", 100 * q, "kJ", $"$10\\%$ of ${1000 * q}$ is ${100 * q}\\,kJ$", [10 * q, 900 * q, 1000 * q, 500 * q]);
            Add("BIO", "BIO11-15", M, $"The stroke volume of a heart is $70\\,mL$ and the heart rate is ${60 + q}$ beats per minute. Find the cardiac output.", 70 * (60 + q), "mL/min", $"$70\\times{60 + q} = {70 * (60 + q)}\\,mL/min$", [130 + q, 70 * 60, 7 * (60 + q), 140 * (60 + q)]);
            Add("BIO", "BIO11-10", E, $"One diploid cell divides by mitosis ${2 + i}$ times in a row, and every daughter cell divides each time. How many cells form?", Math.Pow(2, 2 + i), "", $"$2^{{{2 + i}}} = {F(Math.Pow(2, 2 + i))}$", [2 * (2 + i) + 1, Math.Pow(2, 3 + i), Math.Pow(2, 1 + i), 4 * (2 + i) + 3]);
            Add("BIO", "BIO11-10", M, $"How many functional meiotic divisions are needed to form ${4 * (q + 2)}$ pollen grains?", q + 2, "", $"One meiosis gives 4 pollen grains, so $\\frac{{{4 * (q + 2)}}}{{4}} = {q + 2}$", [4 * (q + 2), 2 * (q + 2), q + 1, q + 4]);
            Add("BIO", "BIO11-14", M, $"The tidal volume of a person is $500\\,mL$ and the breathing rate is ${12 + i}$ breaths per minute. How much air is breathed in each minute?", 500 * (12 + i), "mL", $"$500\\times{12 + i} = {500 * (12 + i)}\\,mL$", [512 + i, 50 * (12 + i), 1000 * (12 + i), 500 * (11 + i)]);
            // ---------- Gujarati ----------
            Add("PHY", "PHY11-02", E, $"એક પદાર્થ સ્થિર સ્થિતિમાંથી ${a}\\,m/s^2$ ના અચળ પ્રવેગથી ગતિ શરૂ કરે છે. ${t}\\,s$ પછી તેનો વેગ કેટલો હશે?", a * t, "m/s", $"$v = u + at = {a * t}\\,m/s$", [0.5 * a * t * t, a + t, a * t / 2.0, a * t + a], Language.Gujarati);
            Add("PHY", "PHY12-03", M, $"${a}\\,A$ વિદ્યુતપ્રવાહ ${t * 2}\\,\\Omega$ અવરોધમાંથી પસાર થાય છે. અવરોધના બે છેડા વચ્ચેનો વિદ્યુતસ્થિતિમાનનો તફાવત શોધો.", a * t * 2, "V", $"$V = IR = {a * t * 2}\\,V$", [t * 2.0 / a, a + t * 2, a * a * t * 2, a * t], Language.Gujarati);
            Add("PHY", "PHY11-05", H, $"${2 * m}\\,kg$ દળ ધરાવતો પદાર્થ ${u}\\,m/s$ વેગથી ગતિ કરે છે. તેની ગતિઊર્જા કેટલી હશે?", m * u * u, "J", $"$K = \\frac{{1}}{{2}}mv^2 = {m * u * u}\\,J$", [2 * m * u * u, m * u, 2 * m * u, m * u * u / 2.0], Language.Gujarati);
            Add("MAT", "MAT12-07", M, $"$\\int_0^{{{p}}} {2 * k}x\\,dx$ ની કિંમત શોધો.", k * p * p, "", $"${k * p * p}$", [2 * k * p, 2 * k * p * p, k * p, k * p * p + p], Language.Gujarati);
            Add("CHE", "CHE11-01", E, $"${F(mm * n)}\\,g$ $\\ce{{{f}}}$ માં કેટલા મોલ હશે? (મોલર દળ $= {F(mm)}\\,g/mol$)", n, "mol", $"${F(n)}\\,mol$", [n * 2, n + 1, n / 2, mm * n], Language.Gujarati);
            // ---------- Hindi ----------
            Add("PHY", "PHY11-04", E, $"${m}\\,kg$ द्रव्यमान की वस्तु पर ${m * a}\\,N$ का बल लगता है। वस्तु का त्वरण कितना होगा?", a, "m/s^2", $"$a = \\frac{{F}}{{m}} = {a}\\,m/s^2$", [m * a * m, m + a, a + 1, a / 2.0], Language.Hindi);
        }
        // A repeated text would be the same question twice.
        return list.GroupBy(x => x.Text).Select(g => g.First()).ToList();
    }
}
