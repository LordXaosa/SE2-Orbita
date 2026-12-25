[Orbita](../README.md) · Português (Brasil) · Windows x64 · SE2 4.1.1.97

# Guia do jogador

## Instalação e início

Modo individual no Windows. Feche o jogo e o carregador. Extraia o arquivo da versão, copie a pasta do plugin para o diretório indicado e ative Orbita.dll no SE2 Plugin Loader. Carregue um mundo e abra o endereço no navegador do mesmo computador.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Configurações** → **Idioma do mapa** → **Idioma do jogo**

## Mapa e prospecção

Arraste para girar, segure Shift ao arrastar para deslocar o mapa e use a roda do mouse para ajustar o zoom. Selecione um objeto para ver detalhes, adicionar um marcador GPS ao jogo ou incluir uma parada na rota. A chegada é estimada. A rota não pilota a nave.

**Configurações** → **Zonas de gravidade dos planetas**

| Tecla | Ação |
|---|---|
| `1` | Objetos |
| `2` | Favoritos |
| `3` | Exploração |
| `4` | Navegação |
| `5` | Tática |
| `J` | Diário de exploração |
| `L` | Frota |
| `K` | Armazém e logística |
| `B` | Favoritos |
| `/` | Buscar |
| `F` | Mostrar todos os objetos |
| `Space` | Para o jogador |
| `,` | Configurações |

### Exploração

Aproxime um detector de minério ligado do asteroide. Selecione o asteroide para priorizar as células ao alcance. Compare a profundidade e as reservas com o mapa de calor. Uma área vazia pode estar inexplorada. Após a perfuração, aguarde pelo menos cinco minutos entre medições.

## Radar e rádio

Ajuste o modo e o alcance no terminal da antena. O radar passivo economiza energia e o ativo detecta alvos pequenos. A guerra eletrônica reduz a visibilidade. Se um posto deixar de enviar dados, confira a energia, a transmissão e os enlaces de rádio até você. Contatos perdidos mostram a última posição conhecida.

Armas e itens de saque são identificados em um raio de 1 km do jogador. O radar ativo também os identifica ao redor da antena até metade do alcance configurado, com um raio mínimo de 1 km. Com alcance de 10 km, o radar ativo identifica alvos a até 5 km da antena. O radar passivo não amplia o alcance de identificação.

Selecione uma nave perdida para ver a posição estimada. O círculo tracejado só aparece se a nave tinha energia e se movia a pelo menos 0,1 m/s no último contato. Estruturas com até cinco blocos não são salvas após a perda de contato. O marcador desaparece quando a destruição é confirmada.

- Apenas antena · Radar passivo · Radar ativo · Guerra eletrônica
- Ativar transmissão
- **Admin** → **Configurações** → **Exigir conexão de rádio**

## Frota e alertas

Acompanhe baterias, gases, danos e munição das suas naves. Localize cargas e compare o estoque com o projeto. As regras só enviam notificações. No modo normal, as antenas no mapa são apenas para consulta.

## Administração

A confirmação vale para todas as abas. Faça uma cópia do mundo antes de editar. Antes de excluir uma nave, confira o número, a distância e a quantidade de blocos. Toda a carga será perdida. A limpeza em lote ignora estruturas com proprietário. Desative o modo administrador ao terminar.

**Admin** → **Administração** → **Excluir nave**

## Diagnóstico e dados

Se a página não abrir, verifique a versão do jogo, o carregador e o registro. Após atualizar, reinicie o SE2 e recarregue a página. Não exponha a porta local. Para fazer backup, feche o jogo e copie a pasta abaixo. O navegador guarda preferências e favoritos. Desative o plugin no carregador.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Compilação do código-fonte

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
