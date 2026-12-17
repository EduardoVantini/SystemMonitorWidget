# SystemMonitorWidget

Widget para a área de trabalho (WPF / .NET 8) que mostra temperatura da CPU, uso de CPU e uso de memória.
Fica no fundo da pilha de janelas (como se fosse parte do papel de parede) e tem um ícone perto do relógio
que exibe a temperatura em tempo real.

## Rodar
```
dotnet run -c Release
```
Precisa de **administrador** (manifest já pede UAC) para ler o sensor de temperatura.

## Publicar
```
dotnet publish -c Release -r win-x64 --self-contained false
```

## Menu do ícone da bandeja
- Travar posição: com travado o mouse atravessa o widget; destravado, arraste para mover.
- Redefinir posição
- Iniciar com o Windows (Agendador de Tarefas, com privilégios elevados)
- Sair

Configurações em `%AppData%\SystemMonitorWidget\settings.json`.
Observação: Win+D / "Mostrar área de trabalho" pode esconder o widget temporariamente.
