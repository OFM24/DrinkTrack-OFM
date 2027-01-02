using System.ComponentModel.DataAnnotations;

namespace DrinkTrack.Api;

public class DrinkTrackOptions
{
    /// <summary>32 bytes en base64. Cifra el estado del acceso con el SSO: nunca se guarda en la base de datos.</summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "Falta DrinkTrack:MasterKey (32 bytes en base64).")]
    public string MasterKey { get; set; } = "";
    public bool ApplyMigrations { get; set; } = true;

    /// <summary>Cerrar los eventos que terminan y revisar los alcaldes.</summary>
    public bool Maintenance { get; set; } = true;

    /// <summary>Pasado este tiempo se vuelve a preguntar al SSO: quien haya perdido el acceso deja de entrar.</summary>
    [Range(5, 24 * 60)]
    public int SessionMinutes { get; set; } = 120;

    /// <summary>
    /// Dirección con la que se entra desde el navegador. Con ella se forman las URL de vuelta del SSO, aunque un proxy intermedio no
    /// conserve el protocolo. Sin ella se usa la de cada petición.
    /// </summary>
    public Uri? PublicUrl { get; set; }

    /// <summary>Hora de Madrid a la que empieza una jornada nueva: lo de antes es todavía la noche anterior. Cambiarla no toca lo ya apuntado.</summary>
    [Range(0, 12)]
    public int NightCutoffHour { get; set; } = 6;
    public SsoOptions Sso { get; set; } = new();
    public DropOptions Drop { get; set; } = new();

    /// <summary>IP o redes (CIDR) de los proxies inversos cuyas cabeceras X-Forwarded-* se aceptan.</summary>
    public List<string> Proxies { get; set; } = [];
}

/// <summary>Drop-OFM, donde se guardan las fotos. En el SSO, esta aplicación debe tener la audiencia de Drop.</summary>
public class DropOptions
{
    /// <summary>La de su inicio, con https. Sin ella no se ofrece añadir fotos.</summary>
    public Uri? Url { get; set; }

    /// <summary>Autoridad que firma su certificado, si no es pública. Igual que la del SSO.</summary>
    public string CaCertificate { get; set; } = "";
}

public class SsoOptions
{
    /// <summary>URL de SSO-OFM, la misma que anuncia como emisor.</summary>
    public string Authority { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";

    /// <summary>
    /// Autoridad que firma el certificado del SSO, si no es pública: el certificado en PEM o solo su base64, en una línea. Sustituye a las del sistema,
    /// solo para hablar con el SSO.
    /// </summary>
    public string CaCertificate { get; set; } = "";

    /// <summary>Rol de esta aplicación que debe tener el usuario en el SSO. Vacío: entra cualquiera al que el SSO deje pasar.</summary>
    public string RequiredRole { get; set; } = "miembro";

    /// <summary>Rol con el que además se ajustan los puntos y se archivan bebidas y locales. También deja entrar.</summary>
    public string AdminRole { get; set; } = "admin";

    public bool IsComplete => Uri.TryCreate(Authority, UriKind.Absolute, out _) && ClientId.Length > 0 && ClientSecret.Length > 0;
}
