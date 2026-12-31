# SystemMonitorWidget

Widget de desktop (WPF, .NET 8, `net8.0-windows`) que mostra temperatura/uso de CPU, memória, top processos, VPN, WSL, Fluig local e uptime. Fica no fundo da pilha de janelas (junto ao papel de parede) e tem ícone na bandeja com a temperatura.

## Estrutura
- `App.xaml.cs` — ciclo principal (DispatcherTimer 1s), ícone/menu da bandeja, início automático, avisos, botão de desligar WSL.
- `MainWindow.xaml(.cs)` — janela transparente; `WndProc` força `HWND_BOTTOM`; travado = `WS_EX_TRANSPARENT`.
- `HardwareReader.cs` — sensores via LibreHardwareMonitorLib (precisa de administrador).
- `ProcessMonitor.cs` — top CPU/RAM por nome de processo e memória do WSL (`vmmemWSL`), amostrado a cada 2s fora da thread da UI.
- `PeakLogger.cs` — log de picos de CPU em `%AppData%\SystemMonitorWidget\picos.log`.
- `SystemStatus.cs` — VPN (adaptadores Fortinet / TAP-Windows / OpenVPN / Wintun), WSL ligado/hora de boot (`vmmemWSL`) e uptime.
- `FluigMonitor.cs` — status do Fluig local no WSL: lê o fim do `server.log` via `\\wsl.localhost\<distro>` + porta HTTP. Marcadores: WFLYSRV0049 (WildFly iniciando), 0025/0026 (WildFly no ar), "Fluig is up and running" (pronto para uso), 0050 (parado). Só consulta com o WSL ligado.
- `BackupMonitor.cs` — lê o `status.json` do backup (`BackupStatusPath`): running/ok/error, percentual, atraso (`BackupLateHours`), processo morto = interrompido. O backup em si é o `C:\Dev\_backup\backup-dev.ps1` (fora do repo), agendado como tarefa `BackupDev` (12h/16h).
- `Settings.cs` — `%AppData%\SystemMonitorWidget\settings.json` (fora do repo, por máquina). Chaves documentadas no README.

## Configuração por ambiente
- Nada de caminho/usuário pessoal no código: distro, scripts, caminho do log, porta e dias para o aviso de reinício vêm do `settings.json`.
- Sem `WslDistro`, o monitoramento do Fluig fica desligado (linha some, "Ver log do Fluig" desabilitado).
- Desligar o WSL com o Fluig rodando corrompe o Fluig; por isso o botão roda o `FluigServiceScript stop` (como root) antes do `wsl --shutdown`. Com o MySQL rodando não tem problema.

## Build e implantação
- Build: `dotnet build -c Release` (o projeto mira net8.0-windows; o SDK instalado é mais novo).
- Atualizar a versão instalada: `publicar.bat` (pede admin, encerra o widget, publica em `%USERPROFILE%\Apps\SystemMonitorWidget` e inicia pela tarefa agendada).
- Início com o Windows: tarefa agendada `SystemMonitorWidget` (logon, RunLevel Highest, atraso 20s, permite bateria, sem limite de tempo) apontando para o exe em `%USERPROFILE%\Apps\SystemMonitorWidget`.

## Cuidados
- O manifest pede `requireAdministrator` (sensor de temperatura).
- Não publicar em `%LOCALAPPDATA%`/`%APPDATA%` a partir do terminal do Claude: o app Claude é MSIX e o Windows redireciona gravações em AppData para a pasta do pacote (o Agendador e o widget não enxergam). Pelo mesmo motivo, o `settings.json` deve ser editado pelo usuário.
- A opção "Iniciar com o Windows" do menu usa `schtasks` com padrões ruins (não inicia na bateria, encerra após 72h, grava o caminho do exe atual) — preferir a tarefa criada manualmente.
- `vmmem` (sem WSL no nome) pode ser a VM do Claude; o WSL é `vmmemWSL`.
- Fluig + MySQL 8.4 com `caching_sha2_password` e `useSSL=false` exige `allowPublicKeyRetrieval=true` na URL JDBC; sem isso o Fluig só conecta depois de alguém logar no MySQL.

## Convenções
- Sem comentários de marcação/tag de alteração no código.
- Trabalhar em branch (não na `main`); deixar as alterações em stage, sem commit.
- Repositório público: não versionar caminhos pessoais, senhas ou dados de clientes.
