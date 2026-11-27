// COPIA: fuente en R_01/tools/_compartido/ConsolaExe.cs  (misma copia en R_04..R_08; no editar las copias)
// ---------------------------------------------------------------------------------------------
// Consola comun de los 5 post-procesadores (Planos, Geometria, Parametros, Posiciones, Tablas). 2026-11-27.
//
//   Post proceso de Geometria                       <- titulo, un color por exe
//     Entrada  C:\...\Temp                     [E]  <- una linea por carpeta + tecla (abre la carpeta/archivo)
//     Salida   C:\...\DATA                     [S]
//     Log      C:\...\Logs                     [L]
//     Errores  C:\...\Logs\Errores             [X]
//
//      N  Archivo                         Fecha       Hora      Seg  OK
//      1  AF_ARQ                          27/11/2026  14:08:12  15,0  OK
//      2  HO_EST_R1                       27/11/2026  14:11:40   0,3  Fallo   (rojo)
//
// N es el numero de exportacion DE ESTA SESION: arranca en 1 cada vez que se abre el exe.
// Auditoria (Logs\ de la carpeta personal):
//   Resultados_<Tipo>_<yyyy-MM>.csv  una fila por archivo: Fecha;Hora;N;Archivo;Segundos;Resultado;Detalle;Error;RAM_MB;Pico_MB;PicoProceso_MB;Equipo
//   Errores\<fecha>_<hora>_<Tipo>_<Archivo>.txt  un archivo por fallo con el error completo (excepcion + pila),
//                                                la entrada, la RAM y el contexto del lote
// Ningun metodo publico lanza excepciones: la consola nunca puede tumbar el exe.
// Sin dependencias; C# 7.3; compila en net472/net48/net8.
// ---------------------------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace UnboxCompartido
{
    public static class Consola
    {
        private sealed class Ruta { public string Nombre; public string Valor; public char Tecla; }

        private static readonly object _candado = new object();
        private static readonly List<Ruta> _rutas = new List<Ruta>();
        private static readonly CultureInfo _es = CultureInfo.GetCultureInfo("es-AR");

        private static string _tipo = "Proceso";
        private static ConsoleColor _color = ConsoleColor.Cyan;
        private static int _n;                 // contador de la sesion
        private static string _nombre = "";
        private static string _entrada = "";
        private static string _detalle = "";
        private static DateTime _inicio;
        private static int _pct = -1;
        private static bool _filaAbierta;
        private static bool _enEsperando;
        private static int _spin;
        private static DateTime _ultPintado = DateTime.MinValue;
        private static long _picoMb;
        private static string _ultimoError;

        /// <summary>Carpeta de los logs de auditoria. Por defecto %LOCALAPPDATA%\MIP\Logs; cada exe la fija desde su carpeta personal.</summary>
        public static string CarpetaLogs = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MIP"), "Logs");

        public static string CarpetaErrores { get { return Path.Combine(CarpetaLogs, "Errores"); } }

        /// <summary>Hora en que arranco el archivo en curso.</summary>
        public static DateTime InicioActual { get { return _inicio; } }

        /// <summary>Contexto del lote ("[N/M] hechos ..."): no se muestra, va a la auditoria.</summary>
        public static void Detalle(string d) { lock (_candado) { _detalle = d ?? ""; } }

        /// <summary>Ruta del archivo de entrada en curso (.bin / carpeta): va a la auditoria si falla.</summary>
        public static void Entrada(string ruta) { lock (_candado) { _entrada = ruta ?? ""; } }

        // ---- encabezado ------------------------------------------------------------------------------------------

        /// <summary>titulo = "POST-PROCESO DE GEOMETRIAS" (se reconoce el tipo); descripcion se ignora;
        /// rutas = { nombre, ruta, tecla_vieja }. Las teclas nuevas son la inicial del nombre.</summary>
        public static void Encabezado(string titulo, string descripcion, string[][] rutas)
        {
            try
            {
                lock (_candado)
                {
                    DetectarTipo(titulo);
                    _rutas.Clear();
                    if (rutas != null)
                        foreach (string[] r in rutas)
                            if (r != null && r.Length >= 2) Agregar(r[0], r[1]);
                    try { Directory.CreateDirectory(CarpetaErrores); } catch { }
                    PodarErrores(30);
                    Agregar("Errores", CarpetaErrores);
                    try { Console.Title = "Post proceso de " + _tipo; } catch { }

                    Console.WriteLine();
                    Console.ForegroundColor = _color;
                    Console.WriteLine("  Post proceso de " + _tipo);
                    foreach (Ruta r in _rutas)
                    {
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.Write("    " + r.Nombre.PadRight(9));
                        Console.ForegroundColor = ConsoleColor.Gray;
                        Console.Write(Recortar(r.Valor, 70).PadRight(71));
                        Console.ForegroundColor = _color;
                        Console.WriteLine("[" + r.Tecla + "]");
                    }
                    Console.WriteLine();
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine(Columnas("N", "Archivo", "Fecha", "Hora", "Seg", "OK"));
                    Console.ResetColor();
                }
            }
            catch { try { Console.ResetColor(); } catch { } }
        }

        private static void Agregar(string nombre, string valor)
        {
            nombre = (nombre ?? "").Trim();
            if (nombre.Length == 0) return;
            char t = char.ToUpperInvariant(nombre[0]);
            if (nombre.StartsWith("Err", StringComparison.OrdinalIgnoreCase)) t = 'X';
            foreach (Ruta r in _rutas) if (r.Tecla == t) return;   // una tecla, una ruta
            _rutas.Add(new Ruta { Nombre = nombre, Valor = valor ?? "", Tecla = t });
        }

        private static void DetectarTipo(string titulo)
        {
            string t = (titulo ?? "").ToUpperInvariant();
            if (t.Contains("GEOMETR")) { _tipo = "Geometria"; _color = ConsoleColor.Cyan; }
            else if (t.Contains("PLANO")) { _tipo = "Planos"; _color = ConsoleColor.Yellow; }
            else if (t.Contains("PARAMETR")) { _tipo = "Parametros"; _color = ConsoleColor.Green; }
            else if (t.Contains("POSICION")) { _tipo = "Posiciones"; _color = ConsoleColor.Magenta; }
            else if (t.Contains("TABLA")) { _tipo = "Tablas"; _color = ConsoleColor.Blue; }
            else { _tipo = string.IsNullOrWhiteSpace(titulo) ? "Proceso" : titulo.Trim(); _color = ConsoleColor.Cyan; }
        }

        public static string Tipo { get { return _tipo; } }

        // ---- teclas ----------------------------------------------------------------------------------------------

        /// <summary>Atiende las teclas pendientes (E/S/L/X...). Se llama sola desde Esperando y FilaProgreso.</summary>
        public static void Teclas()
        {
            try
            {
                while (Console.KeyAvailable)
                {
                    char c = char.ToUpperInvariant(Console.ReadKey(true).KeyChar);
                    foreach (Ruta r in _rutas)
                        if (r.Tecla == c) { Abrir(r.Valor); break; }
                }
            }
            catch { /* sin consola interactiva (stdin redirigido): no hay teclas */ }
        }

        private static void Abrir(string ruta)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ruta)) return;
                if (!File.Exists(ruta) && !Directory.Exists(ruta))
                {
                    string dir = Path.GetDirectoryName(ruta);
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                    ruta = dir;
                }
                Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
            }
            catch { }
        }

        // ---- espera ----------------------------------------------------------------------------------------------

        public static void Esperando(int pendientes)
        {
            Teclas();
            try
            {
                lock (_candado)
                {
                    if (_filaAbierta) return;
                    _enEsperando = true;
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.Write("\r  esperando " + "-\\|/"[_spin++ & 3] + (pendientes > 0 ? " (" + pendientes + " en cola)" : "") + "      ");
                    Console.ResetColor();
                }
            }
            catch { }
        }

        private static void BorrarLinea()
        {
            Console.Write("\r" + new string(' ', Ancho()) + "\r");
            _enEsperando = false;
        }

        // ---- filas -----------------------------------------------------------------------------------------------

        public static void FilaInicio(string nombre, string etapa)
        {
            try
            {
                lock (_candado)
                {
                    if (_filaAbierta) CerrarFila(false, TimeSpan.Zero, "interrumpido: empezo otro archivo sin cerrar este", null);
                    _n++;
                    _ultimoError = null;
                    _nombre = NombreRvt(nombre);
                    _inicio = DateTime.Now;
                    _pct = 0;
                    _filaAbierta = true;
                    _picoMb = RamMb();
                    PintarEnCurso(true);
                }
            }
            catch { }
        }

        public static void FilaProgreso(int pct) { FilaProgreso(pct, null); }

        public static void FilaProgreso(int pct, string etapa)
        {
            Teclas();
            try
            {
                lock (_candado)
                {
                    if (!_filaAbierta) return;
                    int p = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
                    bool cambio = p != _pct;
                    _pct = p;
                    // repintar (y medir la RAM) como mucho 4 veces por segundo: Planos reporta desde varios hilos y
                    // Parametros por cada elemento; pintar la consola en cada llamada cuesta mas que el trabajo
                    if (cambio && (DateTime.Now - _ultPintado).TotalMilliseconds >= 250)
                    {
                        long ram = RamMb(); if (ram > _picoMb) _picoMb = ram;
                        PintarEnCurso(false);
                    }
                }
            }
            catch { }
        }

        /// <summary>Cierra la fila del archivo. resumen: si ok, el detalle (p.ej. "8120 piezas"); si falla, el error completo
        /// (conviene pasar ex.ToString() para que la auditoria tenga la pila).</summary>
        public static void FilaFin(string nombre, TimeSpan t, bool ok, string resumen)
        {
            try
            {
                lock (_candado)
                {
                    if (!_filaAbierta)
                    {   // fallo antes de FilaInicio (p.ej. error leyendo la cola): igual cuenta y se audita
                        _n++;
                        _inicio = DateTime.Now;
                        _picoMb = RamMb();
                        _filaAbierta = true;
                    }
                    if (!string.IsNullOrEmpty(nombre)) _nombre = NombreRvt(nombre);
                    if (t <= TimeSpan.Zero) t = DateTime.Now - _inicio;
                    CerrarFila(ok, t, ok ? resumen : null, ok ? null : resumen);
                }
            }
            catch { }
        }

        /// <summary>Igual que FilaFin(..., false, ...) pero con la excepcion: la auditoria guarda tipo, mensaje y pila.</summary>
        public static void FilaFallo(string nombre, TimeSpan t, Exception ex)
        {
            FilaFin(nombre, t, false, ex == null ? "error desconocido" : ex.ToString());
        }

        private static void CerrarFila(bool ok, TimeSpan t, string detalle, string error)
        {
            DateTime fin = DateTime.Now;
            long ram = RamMb(); if (ram > _picoMb) _picoMb = ram;
            string archivoError = null;
            if (!ok) archivoError = EscribirError(fin, t, error);
            EscribirResultado(fin, t, ok, detalle, error, archivoError, ram);

            BorrarLinea();
            Console.ForegroundColor = ConsoleColor.Gray;
            Console.Write(Columnas(_n.ToString(CultureInfo.InvariantCulture), Recortar(_nombre, 30),
                fin.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), fin.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Segundos(t), ""));
            if (ok) { Console.ForegroundColor = ConsoleColor.Green; Console.WriteLine("OK"); }
            else { Console.ForegroundColor = ConsoleColor.Red; Console.WriteLine("Fallo"); }
            Console.ResetColor();
            _filaAbierta = false;
            _pct = -1;
            _entrada = "";
        }

        private static void PintarEnCurso(bool forzar)
        {
            _ultPintado = DateTime.Now;
            BorrarLinea();
            Console.ForegroundColor = ConsoleColor.DarkGray;
            string fila = Columnas(_n.ToString(CultureInfo.InvariantCulture), Recortar(_nombre, 30),
                _inicio.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), _inicio.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Segundos(DateTime.Now - _inicio), _pct + "%");
            Console.Write(fila.Length > Ancho() ? fila.Substring(0, Ancho()) : fila);
            Console.ResetColor();
        }

        // ---- auditoria -------------------------------------------------------------------------------------------

        private static void EscribirResultado(DateTime fin, TimeSpan t, bool ok, string detalle, string error, string archivoError, long ram)
        {
            try
            {
                Directory.CreateDirectory(CarpetaLogs);
                string csv = Path.Combine(CarpetaLogs, "Resultados_" + _tipo + "_" + fin.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv");
                bool nuevo = !File.Exists(csv);
                var sb = new StringBuilder();
                if (nuevo) sb.Append("Fecha;Hora;N;Archivo;Segundos;Resultado;Detalle;Error;RAM_MB;Pico_MB;PicoProceso_MB;Equipo\r\n");
                sb.Append(fin.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(';')
                  .Append(fin.ToString("HH:mm:ss", CultureInfo.InvariantCulture)).Append(';')
                  .Append(_n).Append(';')
                  .Append(Campo(_nombre)).Append(';')
                  .Append(t.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)).Append(';')
                  .Append(ok ? "OK" : "Fallo").Append(';')
                  .Append(Campo(detalle)).Append(';')
                  .Append(Campo(archivoError != null ? "Errores\\" + archivoError + " | " + PrimeraLinea(error) : "")).Append(';')
                  .Append(ram).Append(';').Append(_picoMb).Append(';').Append(PicoProcesoMb()).Append(';')
                  .Append(Campo(Environment.MachineName)).Append("\r\n");
                AnexarConReintento(csv, sb.ToString());
            }
            catch { }
        }

        private static string EscribirError(DateTime fin, TimeSpan t, string error)
        {
            try
            {
                Directory.CreateDirectory(CarpetaErrores);
                string nombre = fin.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture) + "_" + _tipo + "_" + Seguro(_nombre) + ".txt";
                var sb = new StringBuilder();
                sb.Append("Proceso:   Post proceso de ").Append(_tipo).Append("\r\n");
                sb.Append("Archivo:   ").Append(_nombre).Append("\r\n");
                sb.Append("N sesion:  ").Append(_n).Append("\r\n");
                sb.Append("Inicio:    ").Append(_inicio.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
                sb.Append("Fin:       ").Append(fin.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
                sb.Append("Segundos:  ").Append(t.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)).Append("\r\n");
                sb.Append("Avance:    ").Append(_pct < 0 ? "-" : _pct + "%").Append("\r\n");
                if (!string.IsNullOrEmpty(_entrada)) sb.Append("Entrada:   ").Append(_entrada).Append("\r\n");
                if (!string.IsNullOrEmpty(_detalle)) sb.Append("Lote:      ").Append(_detalle).Append("\r\n");
                sb.Append("RAM:       ").Append(RamMb()).Append(" MB (pico del archivo ").Append(_picoMb).Append(" MB)\r\n");
                sb.Append("Equipo:    ").Append(Environment.MachineName).Append(" / ").Append(Environment.UserName).Append("\r\n");
                sb.Append("Exe:       ").Append(SafeExe()).Append("\r\n");
                sb.Append("\r\n--- Error ---\r\n").Append(string.IsNullOrEmpty(error) ? "(sin detalle)" : error).Append("\r\n");
                File.WriteAllText(Path.Combine(CarpetaErrores, nombre), sb.ToString(), new UTF8Encoding(true));
                _ultimoError = nombre;
                return nombre;
            }
            catch { return null; }
        }

        /// <summary>Mueve la entrada que fallo (el .bin) a Logs\Errores junto a su .txt, en vez de borrarla: asi el fallo se
        /// puede reproducir. Devuelve la ruta nueva o null. Llamar DESPUES de FilaFin/FilaFallo.</summary>
        public static string ApartarEntrada(string ruta)
        {
            try
            {
                if (string.IsNullOrEmpty(ruta) || !File.Exists(ruta)) return null;
                Directory.CreateDirectory(CarpetaErrores);
                string prefijo = _ultimoError != null ? Path.GetFileNameWithoutExtension(_ultimoError) : DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture) + "_" + _tipo;
                string destino = Path.Combine(CarpetaErrores, prefijo + "__" + Path.GetFileName(ruta));
                if (File.Exists(destino)) File.Delete(destino);
                File.Move(ruta, destino);
                return destino;
            }
            catch { return null; }
        }

        /// <summary>Rotacion simple para logs que crecen sin limite: si pasa de maxMb se renombra a .1.log (pisando el anterior)
        /// y se empieza uno nuevo. Llamar al arrancar el exe. Nunca lanza.</summary>
        public static void LimitarLog(string ruta, int maxMb)
        {
            try
            {
                if (string.IsNullOrEmpty(ruta) || !File.Exists(ruta)) return;
                if (new FileInfo(ruta).Length < (long)maxMb * 1024 * 1024) return;
                string viejo = Path.Combine(Path.GetDirectoryName(ruta), Path.GetFileNameWithoutExtension(ruta) + ".1" + Path.GetExtension(ruta));
                if (File.Exists(viejo)) File.Delete(viejo);
                File.Move(ruta, viejo);
            }
            catch { }
        }

        /// <summary>Borra de Logs\Errores lo que tiene mas de 'dias' dias (los .bin apartados pesan). Se llama en Encabezado.</summary>
        private static void PodarErrores(int dias)
        {
            try
            {
                if (!Directory.Exists(CarpetaErrores)) return;
                DateTime limite = DateTime.Now.AddDays(-dias);
                foreach (string f in Directory.GetFiles(CarpetaErrores))
                    try { if (File.GetLastWriteTime(f) < limite) File.Delete(f); } catch { }
            }
            catch { }
        }

        private static void AnexarConReintento(string ruta, string texto)
        {
            for (int i = 0; i < 3; i++)
            {
                try { File.AppendAllText(ruta, texto, new UTF8Encoding(true)); return; }   // BOM al crear: Excel lee bien los acentos
                catch (IOException) { System.Threading.Thread.Sleep(100); }
            }
        }

        // ---- utilidades ------------------------------------------------------------------------------------------

        private static string Columnas(string n, string archivo, string fecha, string hora, string seg, string ok)
        {
            return "  " + n.PadLeft(4) + "  " + archivo.PadRight(30) + "  " + fecha.PadRight(10) + "  " + hora.PadRight(8) + "  " + seg.PadLeft(7) + "  " + ok;
        }

        private static string Segundos(TimeSpan t)
        {
            double s = t.TotalSeconds; if (s < 0) s = 0;
            return s.ToString("F1", _es);
        }

        public static string Duracion(TimeSpan t) { return Segundos(t) + "s"; }

        private static long RamMb()
        {
            try { using (var p = Process.GetCurrentProcess()) return p.WorkingSet64 / (1024 * 1024); }
            catch { return 0; }
        }

        private static long PicoProcesoMb()
        {
            try { using (var p = Process.GetCurrentProcess()) return p.PeakWorkingSet64 / (1024 * 1024); }
            catch { return 0; }
        }

        private static int Ancho()
        {
            try { int w = Console.WindowWidth; return w > 20 ? w - 1 : 119; }
            catch { return 119; }
        }

        private static string Recortar(string s, int max)
        {
            s = (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            return s.Length <= max ? s : s.Substring(0, max - 1) + "~";
        }

        private static readonly string[] _sufijos = { "_DUMP_TOTAL", "_Tablas", "_Geometria", "_Posiciones", "_Parametros", ".bin", ".rvt" };

        /// <summary>Nombre del .rvt sin los sufijos que agregan los volcados (SO_DU_Tablas -> SO_DU).</summary>
        private static string NombreRvt(string nombre)
        {
            string s = (nombre ?? "").Trim();
            bool cambio = true;
            while (cambio)
            {
                cambio = false;
                foreach (string suf in _sufijos)
                    if (s.Length > suf.Length && s.EndsWith(suf, StringComparison.OrdinalIgnoreCase)) { s = s.Substring(0, s.Length - suf.Length); cambio = true; }
            }
            return s;
        }

        private static string Campo(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", " | ").Replace(';', ','); }

        private static string PrimeraLinea(string s)
        {
            s = (s ?? "").Trim();
            int i = s.IndexOfAny(new[] { '\r', '\n' });
            return i < 0 ? s : s.Substring(0, i);
        }

        private static string Seguro(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "") sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            string r = sb.ToString();
            return r.Length == 0 ? "sin_nombre" : (r.Length > 60 ? r.Substring(0, 60) : r);
        }

        private static string SafeExe()
        {
            try { using (var p = Process.GetCurrentProcess()) return p.MainModule.FileName; } catch { return ""; }
        }
    }
}
