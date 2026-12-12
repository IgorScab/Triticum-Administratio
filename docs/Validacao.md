# Registro de validação · Gestão Artesanal 1.0.0

## Ambiente e resultado

Windows x64, build do sistema 26300. SDK .NET 10.0.404, publicação autocontida win-x64 com runtime 10.0.15, WPF, SQLite real e WiX 3.14.1. As bases usadas nos ensaios foram criadas em diretórios de QA. A distribuição do aplicativo inicia um banco vazio.

A execução final do xUnit aprovou **24 de 24 testes**. O arquivo validacao.trx inclui o resultado individual de cada teste. A consulta SQLite independente sobre o banco criado pelo ensaio de interface confirmou que a receita, o caixa, o recebível, o CPV e os saldos físicos fecharam simultaneamente.

| Fluxo | Evidência observada |
|---|---|
| Núcleo financeiro | R$ 720,00 de receita, R$ 432,00 de contribuição, R$ 232,00 de resultado, R$ 86,40/h e equilíbrio em 12 unidades nas premissas de referência. |
| Ficha e escala | Base reutilizável, ingrediente fracionário, embalagem inteira, 6 para 18 peças, três fornadas, bloqueio de ciclo e preservação de versão anterior. |
| Aquisição | Compra de R$ 200,00 paga à vista entra em estoque e reduz caixa. CPV permanece zero. Nova compra e perda usam média móvel sem reprecificar o lote produzido. |
| Produção e estoque | Quatro unidades vendidas de um lote de dez com custo de R$ 100,00 produzem R$ 40,00 de CPV e R$ 60,00 em produto acabado. |
| Reserva | Reservas concorrentes sobre sete de dez peças admitem apenas uma operação. Falta de saldo, lote vencido e repetição de entrega revertem a operação. |
| JIT | Pedido de focaccia, sinal, programação de forno, produção vinculada, reserva automática, entrega, recebimento parcial, devolução e reembolso a pagar. |
| Financeiro | Descontos percentuais e absolutos, taxa de venda, rateio com origem, depreciação mensal, transferências, correções, fechamento e reabertura. |
| Horas | Apontamentos datados preservam as taxas vigentes e bloqueiam intervalos duplicados entre lotes. |
| Cenários | Alterações de preço, perda e volume preservam o snapshot e os saldos reais. Simulação de abertura também funciona com banco operacional vazio. |
| Persistência | Preferência de tema e HEX reaparece ao reabrir o banco. Backup recupera o estado anterior e verifica integridade e SHA-256. Exercitada migração 1 para 2 e restauração de backup da versão 1. |
| Exportações | CSV reaberto com BOM, acentos e centavos. XLSX reaberto com célula numérica e valor esperado. PDF reaberto e renderizado. Os três exemplos estão no pacote de QA. |
| Carga | 500 produtos, 2.000 clientes, 5.000 pedidos e 30.000 lançamentos. Na rodada final, a carga levou 83 ms e a consulta da última página de 100 lançamentos levou 38 ms. São medições desta máquina sobre dados sintéticos. |

## Interface e distribuição

O ensaio com Windows UI Automation percorreu os 12 módulos do executável extraído do instalador final. Foram usados os botões e formulários da aplicação para registrar uma compra de 5 kg por R$ 100,00 a prazo, criar um produto e sua ficha, escalar de 6 para 18 peças, concluir a produção, registrar pedido de quatro peças a R$ 30,00, sinal de R$ 10,00 e entrega. O painel exibiu **R$ 120,00 de receita líquida**. A conferência posterior no banco identificou 3.200 g de insumo, 14 peças acabadas, R$ 8,00 de CPV, R$ 10,00 em caixa e R$ 110,00 a receber.

O instalador foi construído e descompactado. O MSI extraído do Setup.exe e o executável extraído do MSI foram comparados por SHA-256 aos respectivos produtos da publicação. O MSI inclui o executável, o manual e o aviso de licenças. O script de reprodução da interface acompanha os fontes em scripts/Verificar-Interface.ps1.

A instalação administrativa com msiexec encontrou retorno **1601**, com erro de acesso **0x80070005** na conexão ao serviço Windows Installer do ambiente. A validação do registro da instalação, dos atalhos no perfil e da desinstalação em uma instalação convencional do Windows fica pendente. A configuração desses recursos foi inspecionada no MSI. Testes de operação foram executados sobre o binário extraído. Para reproduzir a verificação restante, execute o Setup.exe em um perfil de teste, abra pelo menu Iniciar, crie um banco, desinstale por Aplicativos instalados e verifique a preservação da pasta de dados.

Os fluxos de restauração, simulação, migração e exportação foram exercitados nas mesmas camadas chamadas pela interface. O ensaio gráfico automatizado cobriu o fluxo comercial acima. Uma revisão humana de todas as telas, escalas de DPI e diálogos do Windows permanece pendente. Falta de espaço e falha elétrica real também não foram induzidas.
