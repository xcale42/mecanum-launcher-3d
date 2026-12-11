using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Single source of truth for the Maker's Bench Workshop art bible palette.
    /// Derived from the 3 physical prototype photos (LEGO Technic + blue corrugated PP + masking tape)
    /// over a warm sunlit walnut-and-cutting-mat workbench.
    /// </summary>
    public static class LauncherPalette
    {
        // Environment & Studio Lighting
        public static readonly Color SkyTop          = Hex("#CAD9E8");
        public static readonly Color SkyHorizon      = Hex("#EDE4D5");
        public static readonly Color SkyGround       = Hex("#4C3C2E");
        public static readonly Color KeyLightWarm    = Hex("#FFF0D8");
        public static readonly Color FillLightCool   = Hex("#BDD4EC");
        public static readonly Color RimLightWarm    = Hex("#FFE2B8");
        public static readonly Color AmbientSky      = Hex("#9CB4CC");
        public static readonly Color AmbientEquator  = Hex("#B5AAA0");
        public static readonly Color AmbientGround   = Hex("#4A3A2B");

        // Workbench & Range Props
        public static readonly Color BenchWalnut     = Hex("#73563E");
        public static readonly Color BenchTrimDark   = Hex("#4B3626");
        public static readonly Color CuttingMatBase  = Hex("#284D47");
        public static readonly Color CuttingMatGrid  = Hex("#7EB0A6");
        public static readonly Color RulerCream      = Hex("#EFE7D6");
        public static readonly Color RulerInk        = Hex("#242B33");
        public static readonly Color StudioWall      = Hex("#E3DCD0");
        public static readonly Color StudioBaseboard = Hex("#604938");

        // Physical Prototype Parts (matched to all 3 reference photos)
        public static readonly Color LegoGreenBase   = Hex("#1F9444");
        public static readonly Color LegoRedTechnic  = Hex("#D92B2B");
        public static readonly Color LegoBlueTechnic = Hex("#1C63BA");
        public static readonly Color LegoBlackTechnic= Hex("#252930");
        public static readonly Color LegoLightGray   = Hex("#9AA4AE");
        public static readonly Color LegoDarkGray    = Hex("#5C646E");

        public static readonly Color MotorYellow     = Hex("#F5C324");
        public static readonly Color MotorSteelCan   = Hex("#C3C9D0");
        public static readonly Color MotorEndcapDark = Hex("#343940");
        public static readonly Color ZipTieWhite     = Hex("#ECEAE2");

        public static readonly Color CorrugatedBlue  = Hex("#1F4682");
        public static readonly Color CorrugatedBlueXRay = new Color(0.122f, 0.275f, 0.510f, 0.24f);
        public static readonly Color MaskingTapeTan  = Hex("#D8B67A");
        public static readonly Color CamTranslucent  = new Color(0.91f, 0.89f, 0.82f, 0.84f);
        public static readonly Color LowerCamAmber   = new Color(0.76f, 0.62f, 0.40f, 0.86f);
        public static readonly Color SpringSteel     = Hex("#CDD5DE");
        public static readonly Color WinchWireSilver = Hex("#B8C1CC");

        public static readonly Color PingPongWhite   = Hex("#FAF7EF");
        public static readonly Color PingPongStripe  = Hex("#F08A24");

        // Targets, Accents & VFX
        public static readonly Color AccentAmber     = Hex("#F29F05");
        public static readonly Color TargetCoral     = Hex("#E2573E");
        public static readonly Color TargetTeal      = Hex("#269B8C");
        public static readonly Color TargetGold      = Hex("#F4B92B");
        public static readonly Color DustMoteWarm    = new Color(1.00f, 0.94f, 0.82f, 0.28f);
        public static readonly Color PuffWarm        = new Color(0.95f, 0.88f, 0.72f, 0.72f);

        // UI Tokens (Deep Slate Engineering Glass)
        public static readonly Color UiScrimDark     = new Color(0.082f, 0.114f, 0.149f, 0.80f);
        public static readonly Color UiFadeOverlay   = Hex("#121922");
        public static readonly Color UiPanelBg       = new Color(0.106f, 0.149f, 0.200f, 0.88f);
        public static readonly Color UiPanelBorder   = new Color(0.320f, 0.420f, 0.510f, 0.55f);
        public static readonly Color UiCardBg        = new Color(0.145f, 0.204f, 0.271f, 0.92f);
        public static readonly Color UiButtonNormal  = Hex("#243447");
        public static readonly Color UiButtonHover   = Hex("#314761");
        public static readonly Color UiButtonPressed = Hex("#1A2635");
        public static readonly Color UiButtonActive  = Hex("#D98804");
        public static readonly Color UiFireNormal    = Hex("#C9352B");
        public static readonly Color UiFireHover     = Hex("#E3453B");
        public static readonly Color UiFirePressed   = Hex("#9E251D");
        public static readonly Color UiFeedNormal    = Hex("#1D6AB8");
        public static readonly Color UiFeedHover     = Hex("#2780DB");
        public static readonly Color UiFeedPressed   = Hex("#154E8A");
        public static readonly Color UiAutoNormal    = Hex("#218A56");
        public static readonly Color UiAutoHover     = Hex("#2AA86A");
        public static readonly Color UiAutoPressed   = Hex("#176940");
        public static readonly Color UiTextPrimary   = Hex("#F3F6FA");
        public static readonly Color UiTextSecondary = Hex("#9FB2C6");
        public static readonly Color UiTextDim       = Hex("#6A7D91");
        public static readonly Color UiMeterTrack    = Hex("#17212C");
        public static readonly Color UiReadyGreen    = Hex("#2ECC71");
        public static readonly Color UiWarnAmber     = Hex("#F5B041");

        public static Color Hex(string hex)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c))
                return c;
            return new Color(0.95f, 0.62f, 0.02f, 1f);
        }
    }
}
