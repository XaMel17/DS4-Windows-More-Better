using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MoreBetter
{
    // The outline of a controller, small enough to stand next to its name.
    public sealed class PadIcon : Shape
    {
        const string LeftHalf = "M 9.2,.6 H 6 A 4,4 0 0 0 2,4.6 V 9.4 A 4,4 0 0 0 6,13.4 H 9.2 Z M 4.1,4.6 a 1.5,1.5 0 1 1 3,0 a 1.5,1.5 0 1 1 -3,0 Z M 4.9,8.3 h 1.4 v 1 h 1 v 1.4 h -1 v 1 h -1.4 v -1 h -1 v -1.4 h 1 Z ";
        const string RightHalf = "M 10.8,.6 H 14 A 4,4 0 0 1 18,4.6 V 9.4 A 4,4 0 0 1 14,13.4 H 10.8 Z M 12.9,9.4 a 1.5,1.5 0 1 1 3,0 a 1.5,1.5 0 1 1 -3,0 Z M 13.7,2.9 h 1.4 v 1 h 1 v 1.4 h -1 v 1 h -1.4 v -1 h -1 v -1.4 h 1 Z ";

        static readonly Dictionary<string, Geometry> Shapes = new Dictionary<string, Geometry>
        {
            { "Xbox", Make("M 6.2,.9 C 4,.7 2.8,1.8 2.1,4 C 1.2,6.8 .5,9.3 .7,11.4 C .9,13.5 3,13.9 4.4,12.3 L 6.7,9.9 H 13.3 L 15.6,12.3 C 17,13.9 19.1,13.5 19.3,11.4 C 19.5,9.3 18.8,6.8 17.9,4 C 17.2,1.8 16,.7 13.8,.9 C 13,1 12.8,1.5 12.2,1.5 H 7.8 C 7.2,1.5 7,1 6.2,.9 Z M 3.6,4.8 a 1.9,1.9 0 1 1 3.8,0 a 1.9,1.9 0 1 1 -3.8,0 Z M 10.1,7.1 a 1.6,1.6 0 1 1 3.2,0 a 1.6,1.6 0 1 1 -3.2,0 Z M 13.9,3.2 a 0.8,0.8 0 1 1 1.6,0 a 0.8,0.8 0 1 1 -1.6,0 Z M 13.9,6 a 0.8,0.8 0 1 1 1.6,0 a 0.8,0.8 0 1 1 -1.6,0 Z M 12.5,4.6 a 0.8,0.8 0 1 1 1.6,0 a 0.8,0.8 0 1 1 -1.6,0 Z M 15.3,4.6 a 0.8,0.8 0 1 1 1.6,0 a 0.8,0.8 0 1 1 -1.6,0 Z") },
            { "PlayStation", Make("M 4.4,.9 C 2.9,.9 2.2,1.7 1.7,3.6 C .9,6.6 .2,9.8 .4,11.7 C .6,13.8 2.7,14 3.7,12.3 L 5.3,10 H 14.7 L 16.3,12.3 C 17.3,14 19.4,13.8 19.6,11.7 C 19.8,9.8 19.1,6.6 18.3,3.6 C 17.8,1.7 17.1,.9 15.6,.9 Z M 6.2,2 H 13.8 L 13.2,5.6 H 6.8 Z M 5.95,7.9 a 1.25,1.25 0 1 1 2.5,0 a 1.25,1.25 0 1 1 -2.5,0 Z M 11.55,7.9 a 1.25,1.25 0 1 1 2.5,0 a 1.25,1.25 0 1 1 -2.5,0 Z M 2.8,4.4 a 1.1,1.1 0 1 1 2.2,0 a 1.1,1.1 0 1 1 -2.2,0 Z M 15,4.4 a 1.1,1.1 0 1 1 2.2,0 a 1.1,1.1 0 1 1 -2.2,0 Z") },
            { "Left", Make(LeftHalf) }, { "Right", Make(RightHalf) }, { "Pair", Make(LeftHalf + RightHalf) },
            { "Phone", Make("M 7.6,.2 H 12.4 A 1.8,1.8 0 0 1 14.2,2 V 12 A 1.8,1.8 0 0 1 12.4,13.8 H 7.6 A 1.8,1.8 0 0 1 5.8,12 V 2 A 1.8,1.8 0 0 1 7.6,.2 Z M 7.1,2.2 V 10.9 H 12.9 V 2.2 Z M 9.25,12.35 a .75,.75 0 1 1 1.5,0 a .75,.75 0 1 1 -1.5,0 Z") },
            { "Keys", Make("M 2.4,2 H 17.6 A 1.8,1.8 0 0 1 19.4,3.8 V 10.2 A 1.8,1.8 0 0 1 17.6,12 H 2.4 A 1.8,1.8 0 0 1 .6,10.2 V 3.8 A 1.8,1.8 0 0 1 2.4,2 Z M 2.6,4 h 1.8 v 1.8 h -1.8 Z M 5.8,4 h 1.8 v 1.8 h -1.8 Z M 9.1,4 h 1.8 v 1.8 h -1.8 Z M 12.4,4 h 1.8 v 1.8 h -1.8 Z M 15.6,4 h 1.8 v 1.8 h -1.8 Z M 5.2,8 h 9.6 v 1.8 h -9.6 Z M 2.6,8 h 1.4 v 1.8 h -1.4 Z M 16,8 h 1.4 v 1.8 h -1.4 Z ") }
        };

        const double Size = 1.15;
        static Geometry Make(string path) { var g = Geometry.Parse("F0 " + path).Clone(); g.Transform = new ScaleTransform(Size, Size); g.Freeze(); return g; }

        internal static Geometry Outline(string kind) { return Shapes[kind]; }

        internal static string KindOf(PadInfo p)
        {
            if (p == null) return "Xbox";
            if (p.IsKeys) return "Keys";
            if (p.IsPhone) return "Phone";
            if (p.IsJoyCon) return p.Shape == PadShape.LeftJoyCon ? "Left" : p.Shape == PadShape.RightJoyCon ? "Right" : "Pair";
            return p.IsNintendo ? "Pair" : p.LooksSony ? "PlayStation" : "Xbox";
        }

        string kind = "Xbox";
        public string Kind { get { return kind; } set { if (kind == value) return; kind = value; InvalidateVisual(); } }

        public PadIcon() { Width = 20 * Size; Height = 14 * Size; VerticalAlignment = VerticalAlignment.Center; }

        protected override Geometry DefiningGeometry { get { return Shapes[kind]; } }
    }
}
