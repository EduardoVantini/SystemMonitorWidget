# SystemMonitorWidget

Widget para a área de trabalho (WPF / .NET 8) que mostra temperatura da CPU, uso de CPU e uso de memória.
Fica no fundo da pilha de janelas (como se fosse parte do papel de parede) e tem um ícone perto do relógio
que exibe a temperatura em tempo real.

## O que mostra
- Temperatura, uso de CPU (com clock) e memória
- Top 3 processos por CPU e por RAM (somando processos de mesmo nome)
- Status da VPN (FortiClient / OpenVPN), memória do WSL e tempo ligado
- Status de um Fluig local rodando no WSL (parado / iniciando / pronto), com notificação quando fica pronto para uso
- Aviso para reiniciar quando o PC passa de alguns dias ligado

## Log de picos
Quando a CPU fica acima de 90% por 5 segundos, o widget grava em `%AppData%\SystemMonitorWidget\picos.log`
a hora, a CPU, a temperatura e os 5 processos que mais consumiam (no máximo uma linha por minuto).

## Configuração (`settings.json`)
As configurações ficam em `%AppData%\SystemMonitorWidget\settings.json`, **fora do repositório** — cada máquina tem o seu.
O arquivo é criado (ou completado com as chaves novas) sempre que o widget inicia; depois de editar, saia do widget
(ícone da bandeja → Sair) e abra de novo.

Exemplo:
```json
{
  "Left": 1600,
  "Top": 24,
  "Locked": true,
  "RestartWarnDays": 7,
  "WslDistro": "Ubuntu-24.04",
  "FluigLogPath": "/opt/fluig/inst/appserver/domain/servers/fluig1/log/server.log",
  "FluigHttpPort": 8080,
  "FluigServiceScript": "/home/usuario/service_fluig",
  "FluigLogScript": "/home/usuario/log_fluig.sh"
}
```

| Chave | Para que serve |
|---|---|
| `Left`, `Top`, `Locked` | Posição do widget e se ele está travado (mouse atravessa). Gravados pelo próprio widget. |
| `RestartWarnDays` | Dias ligado até aparecer o aviso de reiniciar. `0` desliga o aviso. |
| `WslDistro` | Nome da distro do WSL onde o Fluig roda (veja com `wsl -l -v`). **Vazio/`null` desliga todo o monitoramento do Fluig.** |
| `FluigLogPath` | Caminho do `server.log` do Fluig dentro da distro. O padrão é o de uma instalação padrão. |
| `FluigHttpPort` | Porta HTTP do Fluig, usada para confirmar que ele está no ar. |
| `FluigServiceScript` | Script que para os serviços do Fluig (chamado como root com o argumento `stop`) antes do `wsl --shutdown`. Sem ele, o botão vira só "Desligar WSL". |
| `FluigLogScript` | Script usado no "Ver log do Fluig". Sem ele, o widget abre um `tail -f` do `FluigLogPath`. |

## Rodar
```
dotnet run -c Release
```
Precisa de **administrador** (manifest já pede UAC) para ler o sensor de temperatura.

## Publicar
```
dotnet publish -c Release -r win-x64 --self-contained false
```

Para atualizar a versão instalada (`%USERPROFILE%\Apps\SystemMonitorWidget`, usada pela tarefa agendada):
execute o `publicar.bat` — ele pede administrador, encerra o widget, publica e inicia de novo.

## Menu do ícone da bandeja
- Travar posição: com travado o mouse atravessa o widget; destravado, arraste para mover.
- Redefinir posição
- Iniciar com o Windows (Agendador de Tarefas, com privilégios elevados)
- Abrir log de picos
- Ver log do Fluig (abre o Windows Terminal; precisa de `WslDistro`)
- Parar Fluig e desligar WSL (roda o `FluigServiceScript stop` como root e depois `wsl --shutdown`, com confirmação)
- Sair

Observação: Win+D / "Mostrar área de trabalho" pode esconder o widget temporariamente.
