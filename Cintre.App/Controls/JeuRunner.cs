using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;   // évite la confusion avec System.IO.Path

namespace Cintre.App.Controls;

public enum EtatJeu { Pret, EnCours, Pause, Perdu }

// Propriétaire : Raïssa (S2-44)
// Mini-jeu façon dinosaure de Chrome : un cintre saute par-dessus des taches et des boutons
// et se baisse sous les chemises volantes. Dessin sur un Canvas, boucle à 60 images par seconde
// (CompositionTarget.Rendering). Aucun son. Toutes les couleurs viennent des ressources du thème.
public class JeuRunner : Canvas
{
    // Physique (en pixels et secondes)
    private const double Gravite = 1500;
    private const double VitesseSaut = 540;
    private const double FacteurChute = 2.6;       // flèche bas en l'air : on retombe plus vite
    private const double VitesseDepart = 300;
    private const double VitesseMax = 720;
    private const double PasDeVitesse = 28;        // gagné tous les 100 points

    // Dessin
    private const double JoueurX = 64;
    private const double JoueurTaille = 44;
    private const double HauteurSol = 56;          // espace sous la ligne de sol

    private sealed class Obstacle
    {
        public FrameworkElement Element = null!;
        public double X, Largeur, Hauteur, Bas;    // Bas = hauteur au-dessus du sol
    }

    private sealed class Bulle
    {
        public Ellipse Forme = null!;
        public double X, Y, Facteur;
    }

    private readonly Random _alea = new();
    private readonly List<Obstacle> _obstacles = new();
    private readonly List<Bulle> _bulles = new();
    private readonly Path _cintre;
    private readonly ScaleTransform _echelleCintre = new(1, 1);
    private readonly Line _sol1, _sol2;

    private double _y, _vy, _distance, _vitesse = VitesseDepart, _prochainEcart;
    private bool _auSol = true, _baisse, _abonne;
    private int _score;
    private TimeSpan _dernier = TimeSpan.MinValue;
    private long _perduTick;

    public EtatJeu Etat { get; private set; } = EtatJeu.Pret;
    public int Score => _score;

    // Peut-on rejouer ? (petite pause après la défaite pour ne pas relancer en tenant la touche Espace)
    public bool PeutRejouer => Etat == EtatJeu.Perdu && Environment.TickCount64 - _perduTick > 500;

    public event Action<EtatJeu>? EtatChange;
    public event Action<int>? ScoreChange;

    public JeuRunner()
    {
        ClipToBounds = true;

        _sol1 = CreerSol(2, "TexteDiscretBrush", new DoubleCollection { 4, 5 });
        _sol2 = CreerSol(2, "SeparateurBrush", new DoubleCollection { 2, 9 });
        Children.Add(_sol1);
        Children.Add(_sol2);

        for (int i = 0; i < 5; i++)
        {
            var forme = new Ellipse { StrokeThickness = 1.5, Fill = Brushes.Transparent, IsHitTestVisible = false };
            forme.SetResourceReference(Shape.StrokeProperty, "SeparateurBrush");
            var taille = 14 + _alea.Next(0, 22);
            forme.Width = forme.Height = taille;
            var bulle = new Bulle { Forme = forme, X = _alea.Next(0, 700), Y = _alea.Next(12, 110), Facteur = 0.08 + _alea.NextDouble() * 0.14 };
            _bulles.Add(bulle);
            Children.Add(forme);
        }

        var geometrie = Application.Current?.TryFindResource("IconCintre") as Geometry
                        ?? Geometry.Parse("M12,8 V6.5 A2,2 0 1 0 10,4.5 M12,8 L3,16 C2,17 2.5,18 4,18 H20 C21.5,18 22,17 21,16 Z");
        _cintre = new Path
        {
            Data = geometrie,
            Stretch = Stretch.Uniform,
            Width = JoueurTaille,
            Height = JoueurTaille,
            StrokeThickness = 2.2,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = _echelleCintre,
            RenderTransformOrigin = new Point(0.5, 1),
            IsHitTestVisible = false
        };
        _cintre.SetResourceReference(Shape.StrokeProperty, "TexteBrush");
        Children.Add(_cintre);

        SizeChanged += (_, _) => Dessiner();
        Loaded += (_, _) => Dessiner();
        Unloaded += (_, _) => Pause();    // fermer la fenêtre arrête la boucle : plus rien ne tourne
    }

    // ---------- Commandes ----------

    // Lance la partie (ou la reprend après une pause)
    public void Demarrer()
    {
        if (Etat is not (EtatJeu.Pret or EtatJeu.Pause)) return;
        _dernier = TimeSpan.MinValue;
        Abonner();
        Changer(EtatJeu.EnCours);
    }

    public void Pause()
    {
        if (Etat != EtatJeu.EnCours) { Desabonner(); return; }
        Desabonner();
        Changer(EtatJeu.Pause);
    }

    // Nouvelle partie depuis le début
    public void Rejouer()
    {
        Reinitialiser();
        _dernier = TimeSpan.MinValue;
        Abonner();
        Changer(EtatJeu.EnCours);
        ScoreChange?.Invoke(0);
    }

    public void Sauter()
    {
        if (Etat != EtatJeu.EnCours || !_auSol) return;
        _auSol = false;
        _vy = VitesseSaut;
    }

    public void SeBaisser(bool baisse) => _baisse = baisse;

    // ---------- Boucle de jeu ----------

    private void Abonner()
    {
        if (_abonne) return;
        CompositionTarget.Rendering += SurRendu;
        _abonne = true;
    }

    private void Desabonner()
    {
        if (!_abonne) return;
        CompositionTarget.Rendering -= SurRendu;
        _abonne = false;
    }

    private void SurRendu(object? expediteur, EventArgs e)
    {
        var temps = ((RenderingEventArgs)e).RenderingTime;
        if (_dernier == TimeSpan.MinValue) { _dernier = temps; return; }
        var dt = Math.Min(0.05, (temps - _dernier).TotalSeconds);   // jamais plus de 50 ms d'un coup
        _dernier = temps;
        if (dt <= 0) return;
        Avancer(dt);
        Dessiner();
    }

    private void Avancer(double dt)
    {
        // Vitesse : elle augmente tous les 100 points
        _vitesse = Math.Min(VitesseMax, VitesseDepart + PasDeVitesse * (_score / 100));
        _distance += _vitesse * dt;
        var nouveauScore = (int)(_distance / 10);
        if (nouveauScore != _score)
        {
            _score = nouveauScore;
            ScoreChange?.Invoke(_score);
        }

        // Le cintre : gravité, saut, chute rapide
        if (!_auSol)
        {
            _vy -= Gravite * (_baisse ? FacteurChute : 1) * dt;
            _y += _vy * dt;
            if (_y <= 0)
            {
                _y = 0;
                _vy = 0;
                _auSol = true;
            }
        }

        // Obstacles : ils défilent vers la gauche, on en ajoute quand il y a de la place
        foreach (var o in _obstacles) o.X -= _vitesse * dt;
        for (int i = _obstacles.Count - 1; i >= 0; i--)
        {
            if (_obstacles[i].X + _obstacles[i].Largeur < -10)
            {
                Children.Remove(_obstacles[i].Element);
                _obstacles.RemoveAt(i);
            }
        }

        bool placeLibre = _obstacles.Count == 0
            ? _distance > 300
            : _obstacles[^1].X < ActualWidth - _prochainEcart;
        if (placeLibre) Apparaitre();

        // Collisions entre rectangles (un peu indulgentes : 3 px)
        if (Touche()) Perdre();
    }

    private bool Touche()
    {
        double gauche = JoueurX + 8, droite = JoueurX + 34;
        double bas = _y, haut = _y + (_baisse && _auSol ? 22 : 38);
        foreach (var o in _obstacles)
        {
            bool horizontal = droite > o.X + 3 && gauche < o.X + o.Largeur - 3;
            bool vertical = bas < o.Bas + o.Hauteur - 3 && haut > o.Bas + 3;
            if (horizontal && vertical) return true;
        }
        return false;
    }

    private void Perdre()
    {
        Desabonner();
        _perduTick = Environment.TickCount64;
        Changer(EtatJeu.Perdu);
    }

    private void Changer(EtatJeu etat)
    {
        Etat = etat;
        EtatChange?.Invoke(etat);
    }

    private void Reinitialiser()
    {
        foreach (var o in _obstacles) Children.Remove(o.Element);
        _obstacles.Clear();
        _y = _vy = _distance = 0;
        _auSol = true;
        _baisse = false;
        _score = 0;
        _vitesse = VitesseDepart;
        _prochainEcart = 0;
        Dessiner();
    }

    // ---------- Dessin ----------

    private void Dessiner()
    {
        double sol = Math.Max(120, ActualHeight - HauteurSol);
        double largeur = Math.Max(ActualWidth, 100);

        // Sol en pointillés qui défile
        PlacerSol(_sol1, sol, largeur, _distance / 2.0);
        PlacerSol(_sol2, sol + 12, largeur, _distance / 4.0);

        // Bulles de fond (défilement lent)
        foreach (var b in _bulles)
        {
            double x = ((b.X - _distance * b.Facteur) % (largeur + 60) + (largeur + 60)) % (largeur + 60) - 30;
            SetLeft(b.Forme, x);
            SetTop(b.Forme, Math.Min(b.Y, sol - 40));
        }

        // Le cintre (il s'écrase quand il se baisse)
        _echelleCintre.ScaleY = _baisse && _auSol ? 0.6 : 1;
        SetLeft(_cintre, JoueurX);
        SetTop(_cintre, sol - _y - JoueurTaille);

        foreach (var o in _obstacles)
        {
            SetLeft(o.Element, o.X);
            SetTop(o.Element, sol - o.Bas - o.Hauteur);
        }
    }

    private static void PlacerSol(Line ligne, double y, double largeur, double decalage)
    {
        ligne.X1 = 0;
        ligne.X2 = largeur;
        ligne.Y1 = ligne.Y2 = y;
        ligne.StrokeDashOffset = decalage;    // un décalage qui grandit = les pointillés avancent vers la gauche
    }

    private Line CreerSol(double epaisseur, string pinceau, DoubleCollection motif)
    {
        var ligne = new Line { StrokeThickness = epaisseur, StrokeDashArray = motif, IsHitTestVisible = false };
        ligne.SetResourceReference(Shape.StrokeProperty, pinceau);
        return ligne;
    }

    // ---------- Obstacles ----------

    private void Apparaitre()
    {
        var tirage = _alea.NextDouble();
        Obstacle o;
        if (_score >= 100 && tirage > 0.78) o = CreerChemise();
        else if (tirage > 0.42) o = CreerBouton();
        else o = CreerTache();

        o.X = ActualWidth + 20;
        Children.Add(o.Element);
        _obstacles.Add(o);
        // Distance avant le prochain : assez pour retomber après un saut, plus longue quand on va vite
        _prochainEcart = _vitesse * 0.85 + 80 + _alea.NextDouble() * _vitesse * 0.8;
    }

    private static Obstacle CreerTache()
    {
        var forme = new Path
        {
            Data = Geometry.Parse("M0,12 C0,4 10,0 18,3 C24,-2 38,2 40,10 C42,14 34,16 28,16 L8,16 C3,16 0,15 0,12 Z"),
            Stretch = Stretch.Fill,
            Width = 42,
            Height = 16,
            IsHitTestVisible = false
        };
        forme.SetResourceReference(Shape.FillProperty, "AccentBrush");
        return new Obstacle { Element = forme, Largeur = 42, Hauteur = 16, Bas = 0 };
    }

    // Un bouton : rond avec deux trous
    private static Obstacle CreerBouton()
    {
        var conteneur = new Canvas { Width = 26, Height = 26, IsHitTestVisible = false };
        var rond = new Ellipse { Width = 26, Height = 26, StrokeThickness = 3 };
        rond.SetResourceReference(Shape.FillProperty, "CarteBrush");
        rond.SetResourceReference(Shape.StrokeProperty, "PrimaireFonceBrush");
        conteneur.Children.Add(rond);
        foreach (var dx in new[] { 6.5, 14.5 })
        {
            var trou = new Ellipse { Width = 5, Height = 5 };
            trou.SetResourceReference(Shape.FillProperty, "PrimaireFonceBrush");
            SetLeft(trou, dx);
            SetTop(trou, 10.5);
            conteneur.Children.Add(trou);
        }
        return new Obstacle { Element = conteneur, Largeur = 26, Hauteur = 26, Bas = 0 };
    }

    // Une chemise qui vole à hauteur de tête : il faut se baisser
    private static Obstacle CreerChemise()
    {
        var forme = new Path
        {
            Data = Geometry.Parse("M0,6 L10,0 L14,4 L18,0 L28,6 L24,12 L21,10 L21,26 L7,26 L7,10 L4,12 Z"),
            Stretch = Stretch.Fill,
            Width = 40,
            Height = 32,
            IsHitTestVisible = false
        };
        forme.SetResourceReference(Shape.FillProperty, "PrimaireBrush");
        return new Obstacle { Element = forme, Largeur = 40, Hauteur = 32, Bas = 34 };
    }
}
