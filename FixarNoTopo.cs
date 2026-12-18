// Fixar no topo: mantém pastas no começo da lista do Explorer sem renomeá-las.
//  - Por nome: o desktop.ini da pasta define um nome EXIBIDO que começa com espaço + alfinete.
//    (o alfinete sozinho seria ordenado no fim; o espaço é o que leva a pasta ao topo)
//  - Por data: as datas de modificação e de criação viram 2099 (a pasta Downloads costuma ser
//    agrupada pela de criação); o vigia reaplica a de modificação quando o conteúdo muda.
// O estado original fica no próprio desktop.ini, então "Desafixar" funciona mesmo se a pasta for movida.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("Fixar no topo")]
[assembly: AssemblyProduct("Fixar no topo")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Program
{
    const string App = "FixarNoTopo";
    const string Titulo = "Fixar no topo";
    const string Shell = ".ShellClassInfo";
    const string Nome = "LocalizedResourceName";
    const string Prefixo = "\u00A0\U0001F4CC ";
    static readonly string[] Menus = { @"Software\Classes\Directory\shell\FixarNoTopo", @"Software\Classes\lnkfile\shell\FixarNoTopo" };
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Uninst = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\FixarNoTopo";
    static readonly DateTime Futuro = new DateTime(2099, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    static readonly string Exe = Assembly.GetExecutingAssembly().Location;
    static readonly string Base = Path.GetDirectoryName(Exe);
    static readonly string Lista = Path.Combine(Base, "fixadas.txt");
    static readonly string Destino = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", App);
    static bool quieto;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool WritePrivateProfileString(string s, string k, string v, string f);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetPrivateProfileString(string s, string k, string d, StringBuilder b, int n, string f);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHChangeNotify(int ev, uint flags, string a, string b);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string f, uint acesso, uint share, IntPtr sec, uint modo, uint flags, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileTime(SafeFileHandle h, long[] criacao, long[] acesso, long[] modificacao);

    // As funções prontas do .NET falham se outro programa estiver com a pasta aberta.
    // Pedir só "gravar atributos" funciona mesmo com ela em uso.
    static void MudarData(string p, long[] criacao, long[] modificacao)
    {
        const uint GRAVAR_ATRIBUTOS = 0x100, SHARE_TUDO = 7, ABRIR = 3, ACEITA_PASTA = 0x02000000;
        using (var h = CreateFile(p, GRAVAR_ATRIBUTOS, SHARE_TUDO, IntPtr.Zero, ABRIR, ACEITA_PASTA, IntPtr.Zero))
            if (h.IsInvalid || !SetFileTime(h, criacao, null, modificacao))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    static void SetCriacao(string p, DateTime d) { MudarData(p, new[] { d.ToFileTimeUtc() }, null); }
    static void SetModificacao(string p, DateTime d) { MudarData(p, null, new[] { d.ToFileTimeUtc() }); }

    [STAThread]
    static int Main(string[] argv)
    {
        var args = argv.ToList();
        quieto = args.Remove("--quieto");
        string cmd = args.Count > 0 ? args[0] : "";
        try
        {
            switch (cmd)
            {
                case "--fixar": ComTrava(() => { string p = Arg(args); if (EhAtalho(p)) FixarAtalho(p); else Fixar(p); }); return 0;
                case "--desafixar": ComTrava(() => { string p = Arg(args); if (EhAtalho(p)) DesafixarAtalho(p); else Desafixar(p); }); return 0;
                case "--vigiar": Vigiar(); return 0;
                case "--instalar": Instalar(); return 0;
                case "--desinstalar": Desinstalar(); return 0;
                case "": Menu(); return 0;
                default: throw new Exception("Opção desconhecida: " + cmd);
            }
        }
        catch (Exception e) { Avisar(e.Message, MessageBoxIcon.Warning); return 1; }
    }

    static string Arg(List<string> a)
    {
        if (a.Count < 2) throw new Exception("Faltou informar a pasta.");
        return Path.GetFullPath(a[1]);
    }

    static void Avisar(string msg, MessageBoxIcon icone)
    {
        if (quieto) Console.Error.WriteLine(msg);
        else MessageBox.Show(msg, Titulo, MessageBoxButtons.OK, icone);
    }

    // ---------- trava entre processos (uma instância por pasta selecionada pode rodar junto) ----------

    static string Id(string tipo)
    {
        uint h = 2166136261;
        foreach (char c in Base.ToLowerInvariant()) h = unchecked((h ^ c) * 16777619);
        return @"Local\" + App + "-" + tipo + "-" + h.ToString("x8");
    }

    static void ComTrava(Action acao)
    {
        using (var m = new Mutex(false, Id("lista")))
        {
            bool ok;
            try { ok = m.WaitOne(15000); } catch (AbandonedMutexException) { ok = true; }
            if (!ok) throw new Exception("O programa está ocupado. Tente de novo.");
            try { acao(); } finally { m.ReleaseMutex(); }
        }
    }

    static List<string> LerLista()
    {
        return File.Exists(Lista) ? File.ReadAllLines(Lista).Where(l => l != "").ToList() : new List<string>();
    }

    static void GravarLista(IEnumerable<string> itens)
    {
        string tmp = Lista + ".tmp";
        File.WriteAllLines(tmp, itens.Distinct(StringComparer.OrdinalIgnoreCase), Encoding.UTF8);
        if (File.Exists(Lista)) File.Replace(tmp, Lista, null); else File.Move(tmp, Lista);
    }

    static bool Igual(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

    // ---------- desktop.ini ----------

    static string Ini(string pasta) { return Path.Combine(pasta, "desktop.ini"); }

    static string Ler(string ini, string sec, string chave)
    {
        var b = new StringBuilder(2048);
        GetPrivateProfileString(sec, chave, "", b, b.Capacity, ini);
        return b.ToString();
    }

    static void Gravar(string ini, string sec, string chave, string valor)
    {
        if (!WritePrivateProfileString(sec, chave, valor, ini))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    static bool Fixada(string pasta) { return Ler(Ini(pasta), App, "Id") != ""; }

    static void GravarRotulo(string pasta)
    {
        string nome = Ler(Ini(pasta), App, "NomeExibido");
        if (nome == "") nome = Path.GetFileName(pasta);
        Gravar(Ini(pasta), Shell, Nome, Prefixo + nome);
    }

    static void Notificar(string pasta)
    {
        const uint PATHW = 5, FLUSH = 0x1000;
        SHChangeNotify(0x2000, PATHW | FLUSH, pasta, null);                        // UPDATEITEM
        SHChangeNotify(0x1000, PATHW | FLUSH, Path.GetDirectoryName(pasta), null); // UPDATEDIR
    }

    // ---------- fixar / desafixar ----------

    static void Validar(string pasta)
    {
        if (!Directory.Exists(pasta)) throw new Exception("Pasta não encontrada:\n" + pasta);
        bool sistema = Path.GetDirectoryName(pasta) == null
            || (File.GetAttributes(pasta) & FileAttributes.System) != 0
            || Ler(Ini(pasta), Shell, Nome).StartsWith("@");
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (Igual(pasta, win) || pasta.StartsWith(win + @"\", StringComparison.OrdinalIgnoreCase)) sistema = true;
        foreach (Environment.SpecialFolder s in Enum.GetValues(typeof(Environment.SpecialFolder)))
            if (Igual(pasta, Environment.GetFolderPath(s))) sistema = true;
        if (sistema) throw new Exception("Esta é uma pasta do sistema e não pode ser fixada:\n" + pasta);
    }

    static void Fixar(string pasta)
    {
        pasta = pasta.TrimEnd('\\');
        if (!Directory.Exists(pasta) || !Fixada(pasta))
        {
            Validar(pasta);
            string ini = Ini(pasta);
            DateTime data = Directory.GetLastWriteTimeUtc(pasta);
            DateTime criacao = Directory.GetCreationTimeUtc(pasta);
            var attrPasta = File.GetAttributes(pasta);
            bool existia = File.Exists(ini);
            FileAttributes attrIni = existia ? File.GetAttributes(ini) : FileAttributes.Normal;
            byte[] original = existia ? File.ReadAllBytes(ini) : null;
            try
            {
                // UTF-16 é necessário para o alfinete e para acentos.
                string texto = existia ? File.ReadAllText(ini, Encoding.Default) : "";
                if (existia) File.SetAttributes(ini, FileAttributes.Normal);
                File.WriteAllText(ini, texto, Encoding.Unicode);
                Gravar(ini, App, "NomeExibido", Ler(ini, Shell, Nome));
                Gravar(ini, App, "Data", data.Ticks.ToString());
                Gravar(ini, App, "Criacao", criacao.Ticks.ToString());
                Gravar(ini, App, "SomenteLeitura", (attrPasta & FileAttributes.ReadOnly) != 0 ? "1" : "0");
                Gravar(ini, App, "IniExistia", existia ? "1" : "0");
                Gravar(ini, App, "IniAtributos", ((int)attrIni).ToString());
                Gravar(ini, App, "Id", Guid.NewGuid().ToString("N"));
                GravarRotulo(pasta);
                File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
                // O Explorer só lê o desktop.ini de pastas marcadas assim (não bloqueia nada dentro dela).
                File.SetAttributes(pasta, attrPasta | FileAttributes.ReadOnly);
                SetCriacao(pasta, Futuro);
                SetModificacao(pasta, Futuro);
            }
            catch (Exception e)
            {
                try
                {
                    if (File.Exists(ini)) File.SetAttributes(ini, FileAttributes.Normal);
                    if (existia) { File.WriteAllBytes(ini, original); File.SetAttributes(ini, attrIni); }
                    else File.Delete(ini);
                    File.SetAttributes(pasta, attrPasta);
                    SetCriacao(pasta, criacao);
                    SetModificacao(pasta, data);
                }
                catch { }
                throw new Exception("Não foi possível fixar:\n" + pasta + "\n\n" + e.Message);
            }
        }
        var l = LerLista();
        l.Add(pasta);
        GravarLista(l);
        Notificar(pasta);
    }

    static void Desafixar(string pasta)
    {
        pasta = pasta.TrimEnd('\\');
        if (!Directory.Exists(pasta)) throw new Exception("Pasta não encontrada:\n" + pasta);
        if (!Fixada(pasta)) throw new Exception("Esta pasta não está fixada:\n" + pasta);
        string ini = Ini(pasta);
        DateTime data = Directory.GetLastWriteTimeUtc(pasta);
        if (EhFuturo(data)) data = new DateTime(long.Parse(Ler(ini, App, "Data")), DateTimeKind.Utc);
        var criacao = new DateTime(long.Parse(Ler(ini, App, "Criacao")), DateTimeKind.Utc);
        string nome = Ler(ini, App, "NomeExibido");
        bool somenteLeitura = Ler(ini, App, "SomenteLeitura") == "1";
        bool existia = Ler(ini, App, "IniExistia") == "1";
        var attrIni = (FileAttributes)int.Parse(Ler(ini, App, "IniAtributos"));

        File.SetAttributes(ini, FileAttributes.Normal);
        Gravar(ini, Shell, Nome, nome == "" ? null : nome);
        Gravar(ini, App, null, null);
        // Só apaga o arquivo se fomos nós que o criamos e ninguém pôs mais nada nele (ex.: ícone).
        bool vazio = File.ReadAllLines(ini).All(x => x.Trim() == "" || Igual(x.Trim(), "[" + Shell + "]"));
        if (!existia && vazio) File.Delete(ini);
        else
        {
            File.SetAttributes(ini, existia ? attrIni : FileAttributes.Hidden | FileAttributes.System);
            if (!existia) somenteLeitura = true; // há personalização nova que depende do atributo
        }
        if (!somenteLeitura) File.SetAttributes(pasta, File.GetAttributes(pasta) & ~FileAttributes.ReadOnly);
        SetCriacao(pasta, criacao);
        SetModificacao(pasta, data);

        GravarLista(LerLista().Where(p => !Igual(p, pasta)));
        Notificar(pasta);
    }

    static bool EhFuturo(DateTime d) { return Math.Abs((d - Futuro).TotalDays) < 1; }

    // ---------- atalhos (.lnk) ----------
    // Atalho é arquivo e não tem desktop.ini. Como nada depende do nome dele, aqui o arquivo é
    // renomeado de verdade; as datas originais ficam em atalhos.txt (caminho, modificação, criação).

    static readonly string ListaAtalhos = Path.Combine(Base, "atalhos.txt");

    static bool EhAtalho(string p) { return p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(p); }

    static Dictionary<string, long[]> LerAtalhos()
    {
        var d = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(ListaAtalhos))
            foreach (string l in File.ReadAllLines(ListaAtalhos))
            {
                string[] c = l.Split('\t'); long m, n;
                if (c.Length == 3 && long.TryParse(c[1], out m) && long.TryParse(c[2], out n)) d[c[0]] = new[] { m, n };
            }
        return d;
    }

    static void GravarAtalhos(Dictionary<string, long[]> d)
    {
        string tmp = ListaAtalhos + ".tmp";
        File.WriteAllLines(tmp, d.Select(x => x.Key + "\t" + x.Value[0] + "\t" + x.Value[1]), Encoding.UTF8);
        if (File.Exists(ListaAtalhos)) File.Replace(tmp, ListaAtalhos, null); else File.Move(tmp, ListaAtalhos);
    }

    static void NotificarAtalho(string de, string para)
    {
        if (de != para) SHChangeNotify(1, 0x1005, de, para); // RENAMEITEM
        SHChangeNotify(0x2000, 0x1005, para, null);          // UPDATEITEM
    }

    static void FixarAtalho(string p)
    {
        if (!File.Exists(p)) throw new Exception("Atalho não encontrado:\n" + p);
        var d = LerAtalhos();
        if (d.ContainsKey(p)) return;
        string nome = Path.GetFileName(p);
        string novo = nome.StartsWith(Prefixo) ? p : Path.Combine(Path.GetDirectoryName(p), Prefixo + nome);
        DateTime data = File.GetLastWriteTimeUtc(p);
        if (EhFuturo(data)) data = DateTime.UtcNow;
        DateTime criacao = File.GetCreationTimeUtc(p);
        if (EhFuturo(criacao)) criacao = data;
        if (novo != p) File.Move(p, novo);
        try
        {
            d[novo] = new[] { data.Ticks, criacao.Ticks };
            GravarAtalhos(d);
            SetCriacao(novo, Futuro);
            SetModificacao(novo, Futuro);
        }
        catch
        {
            d.Remove(novo); GravarAtalhos(d);
            if (novo != p) File.Move(novo, p);
            SetCriacao(p, criacao);
            SetModificacao(p, data);
            throw;
        }
        NotificarAtalho(p, novo);
    }

    static void DesafixarAtalho(string p)
    {
        if (!File.Exists(p)) throw new Exception("Atalho não encontrado:\n" + p);
        var d = LerAtalhos();
        string nome = Path.GetFileName(p);
        long[] datas;
        bool naLista = d.TryGetValue(p, out datas);
        if (!naLista && !nome.StartsWith(Prefixo)) throw new Exception("Este atalho não está fixado:\n" + p);
        DateTime data = File.GetLastWriteTimeUtc(p);
        if (EhFuturo(data)) data = naLista ? new DateTime(datas[0], DateTimeKind.Utc) : DateTime.UtcNow;
        string novo = nome.StartsWith(Prefixo) ? Path.Combine(Path.GetDirectoryName(p), nome.Substring(Prefixo.Length)) : p;
        string semExt = novo.Substring(0, novo.Length - 4);
        for (int n = 2; novo != p && File.Exists(novo); n++) novo = semExt + " (" + n + ").lnk";
        if (novo != p) File.Move(p, novo);
        SetCriacao(novo, naLista ? new DateTime(datas[1], DateTimeKind.Utc) : data);
        SetModificacao(novo, data);
        d.Remove(p);
        GravarAtalhos(d);
        NotificarAtalho(p, novo);
    }

    static void ConferirAtalhos()
    {
        var d = LerAtalhos();
        bool mudou = false;
        foreach (string p in d.Keys.ToList())
        {
            try
            {
                if (File.Exists(p))
                {
                    DateTime data = File.GetLastWriteTimeUtc(p);
                    if (EhFuturo(data)) continue;
                    d[p][0] = data.Ticks; mudou = true;
                    SetModificacao(p, Futuro);
                    NotificarAtalho(p, p);
                    continue;
                }
                // Renomeado: é o único .lnk com data futura ali que não está na lista.
                string mae = Path.GetDirectoryName(p);
                if (!Directory.Exists(mae)) continue;
                var novos = Directory.GetFiles(mae, "*.lnk").Where(x => !d.ContainsKey(x) && EhFuturo(File.GetLastWriteTimeUtc(x))).ToList();
                if (novos.Count == 1)
                {
                    string nome = Path.GetFileName(novos[0]).TrimStart('\u00A0', ' ');
                    if (nome.StartsWith("\U0001F4CC")) nome = nome.Substring(2).TrimStart('\u00A0', ' ');
                    string certo = Path.Combine(mae, Prefixo + nome);
                    if (certo != novos[0] && !File.Exists(certo)) File.Move(novos[0], certo); else certo = novos[0];
                    d[certo] = d[p];
                    NotificarAtalho(novos[0], certo);
                }
                d.Remove(p); mudou = true; // sem candidato: foi apagado ou movido
            }
            catch { }
        }
        if (mudou) GravarAtalhos(d);
    }

    // ---------- vigia ----------

    static void Vigiar()
    {
        bool novo;
        using (var unico = new Mutex(true, Id("vigia"), out novo))
        {
            if (!novo) return;
            using (var sair = new EventWaitHandle(false, EventResetMode.ManualReset, Id("sair")))
            {
                var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var proximaBusca = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                do
                {
                    try { ComTrava(() => Conferir(ids, proximaBusca)); } catch { }
                } while (!sair.WaitOne(3000));
            }
        }
    }

    static void Conferir(Dictionary<string, string> ids, Dictionary<string, DateTime> proximaBusca)
    {
        ConferirAtalhos();
        var lista = LerLista();
        bool mudou = false;
        for (int i = 0; i < lista.Count; i++)
        {
            string p = lista[i];
            try
            {
                if (Directory.Exists(p))
                {
                    if (!ids.ContainsKey(p))
                    {
                        string id = Ler(Ini(p), App, "Id");
                        if (id == "") { lista.RemoveAt(i--); mudou = true; continue; }
                        ids[p] = id;
                    }
                    string renomeada = SincronizarNome(p);
                    if (renomeada != null)
                    {
                        ids[renomeada] = ids[p]; ids.Remove(p);
                        lista[i] = renomeada; mudou = true;
                        continue;
                    }
                    DateTime d = Directory.GetLastWriteTimeUtc(p);
                    if (EhFuturo(d)) continue;
                    if (!Fixada(p)) { ids.Remove(p); lista.RemoveAt(i--); mudou = true; continue; }
                    Gravar(Ini(p), App, "Data", d.Ticks.ToString()); // guarda a data real mais recente
                    SetModificacao(p, Futuro);
                    Notificar(p);
                    continue;
                }
                // Sumiu: se foi renomeada, está na mesma pasta-mãe com o mesmo Id.
                string mae = Path.GetDirectoryName(p), alvo;
                DateTime quando;
                if (!ids.TryGetValue(p, out alvo) || !Directory.Exists(mae)) continue;
                if (proximaBusca.TryGetValue(p, out quando) && DateTime.UtcNow < quando) continue;
                proximaBusca[p] = DateTime.UtcNow.AddMinutes(1);
                string achada = Directory.GetDirectories(mae).FirstOrDefault(x => Ler(Ini(x), App, "Id") == alvo);
                if (achada == null) continue;
                ids.Remove(p); proximaBusca.Remove(p);
                ids[achada] = alvo;
                lista[i] = achada; mudou = true;
                GravarRotulo(achada);
                Notificar(achada);
            }
            catch { } // uma pasta com problema não pode parar as outras
        }
        if (mudou) GravarLista(lista);
    }

    // F2 no Explorer, numa pasta com nome exibido, só troca o nome exibido.
    // Aqui isso vira uma renomeação de verdade. Devolve o novo caminho, se mudou.
    static string SincronizarNome(string p)
    {
        string ini = Ini(p), rotulo = Ler(ini, Shell, Nome), exibido = Ler(ini, App, "NomeExibido");
        string esperado = exibido == "" ? Path.GetFileName(p) : exibido;
        if (rotulo == Prefixo + esperado || !Fixada(p)) return null;
        string novo = rotulo.Replace("\U0001F4CC", "").Trim().TrimEnd('.', ' ');
        string destino = null;
        if (novo != "" && novo != esperado && novo.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
        {
            if (exibido != "") Gravar(ini, App, "NomeExibido", novo);
            else
            {
                string alvo = Path.Combine(Path.GetDirectoryName(p), novo);
                // Nome já usado por outro item: vira "nome (2)", como o Windows faz.
                string livre = alvo;
                for (int n = 2; !Igual(livre, p) && (Directory.Exists(livre) || File.Exists(livre)); n++)
                    livre = alvo + " (" + n + ")";
                // Em uso: a exceção sobe e o vigia tenta de novo na próxima volta.
                if (Igual(livre, p)) // só maiúsculas/minúsculas mudaram
                {
                    string tmp = p + "~" + Guid.NewGuid().ToString("N");
                    Directory.Move(p, tmp); Directory.Move(tmp, livre);
                }
                else Directory.Move(p, livre);
                destino = livre;
            }
        }
        GravarRotulo(destino ?? p);
        // O Explorer só relê o nome exibido se a data da pasta mudar; uns segundos bastam.
        SetModificacao(destino ?? p, Futuro.AddSeconds(2 + DateTime.UtcNow.TimeOfDay.TotalSeconds % 3600));
        SHChangeNotify(0x20000, 0x1005, p, destino ?? p); // RENAMEFOLDER: atualiza janelas abertas
        Notificar(destino ?? p);
        return destino;
    }

    static void PararVigia()
    {
        EventWaitHandle sair;
        if (!EventWaitHandle.TryOpenExisting(Id("sair"), out sair)) return;
        using (sair) sair.Set();
        using (var m = new Mutex(false, Id("vigia")))
        {
            try { if (m.WaitOne(15000)) m.ReleaseMutex(); } catch (AbandonedMutexException) { m.ReleaseMutex(); }
        }
    }

    // ---------- instalação ----------

    static void Menu()
    {
        bool instalado = Igual(Base, Destino);
        string q = instalado ? "Desinstalar o Fixar no topo?\n\nTodas as pastas serão desafixadas."
                             : "Instalar o Fixar no topo no menu do Explorer?";
        if (MessageBox.Show(q, Titulo, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (instalado) Desinstalar(); else Instalar();
    }

    static void Instalar()
    {
        string alvo = Path.Combine(Destino, App + ".exe");
        if (!Igual(Exe, alvo))
        {
            Directory.CreateDirectory(Destino);
            if (File.Exists(alvo)) // atualização: fecha o vigia antigo antes de trocar o arquivo
                foreach (var p in Process.GetProcessesByName(App))
                    try { if (Igual(p.MainModule.FileName, alvo)) { p.Kill(); p.WaitForExit(5000); } } catch { }
            File.Copy(Exe, alvo, true);
        }
        string q = "\"" + alvo + "\"";
        foreach (string m in Menus)
        {
            CriarMenu(m + "1", "Fixar no topo", "imageres.dll,-5100", q + " --fixar \"%1\"");
            CriarMenu(m + "2", "Desafixar do topo", "imageres.dll,-5101", q + " --desafixar \"%1\"");
        }
        using (var k = Registry.CurrentUser.CreateSubKey(Run)) k.SetValue(App, q + " --vigiar");
        using (var k = Registry.CurrentUser.CreateSubKey(Uninst))
        {
            k.SetValue("DisplayName", Titulo);
            k.SetValue("DisplayVersion", "1.0");
            k.SetValue("UninstallString", q + " --desinstalar");
            k.SetValue("InstallLocation", Destino);
            k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
        }
        Process.Start(new ProcessStartInfo(alvo, "--vigiar") { UseShellExecute = true });
        Avisar("Instalado!\n\nClique com o botão direito numa pasta, escolha \"Mostrar mais opções\" e depois \"Fixar no topo\".",
            MessageBoxIcon.Information);
    }

    static void CriarMenu(string chave, string texto, string icone, string comando)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(chave)) { k.SetValue("MUIVerb", texto); k.SetValue("Icon", icone); }
        using (var k = Registry.CurrentUser.CreateSubKey(chave + @"\command")) k.SetValue("", comando);
    }

    static void Desinstalar()
    {
        if (!Igual(Base, Destino)) throw new Exception("Desinstale pelas Configurações do Windows, em Aplicativos.");
        PararVigia();
        var falhas = new List<string>();
        ComTrava(() =>
        {
            foreach (string p in LerLista())
                try { Desafixar(p); } catch { falhas.Add(p); }
            foreach (string p in LerAtalhos().Keys.ToList())
                try { DesafixarAtalho(p); } catch { falhas.Add(p); }
        });
        if (falhas.Count > 0)
            throw new Exception("Estas pastas não puderam ser desafixadas (foram movidas ou o disco está desconectado?):\n\n"
                + string.Join("\n", falhas) + "\n\nNada foi removido. Para ignorá-las, apague as linhas delas em:\n" + Lista + "\n" + ListaAtalhos);
        foreach (string m in Menus)
        {
            Registry.CurrentUser.DeleteSubKeyTree(m + "1", false);
            Registry.CurrentUser.DeleteSubKeyTree(m + "2", false);
        }
        Registry.CurrentUser.DeleteSubKeyTree(Uninst, false);
        using (var k = Registry.CurrentUser.CreateSubKey(Run)) k.DeleteValue(App, false);
        File.Delete(Lista);
        File.Delete(ListaAtalhos);
        Avisar("Desinstalado. Suas pastas voltaram ao normal.", MessageBoxIcon.Information);
        // O executável não consegue se apagar enquanto roda.
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del \"" + Exe + "\" & rmdir \"" + Destino + "\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }
}
