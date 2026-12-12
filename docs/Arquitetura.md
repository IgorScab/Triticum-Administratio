# Arquitetura e regras de apuração

## Execução local

O ponto de composição de dependências é App.OnStartup. Ele abre Database, injeta o banco em Business e entrega o serviço à janela e ao modelo de navegação. O WPF utiliza bindings, comandos e formulários descritos em forms.json. A camada de apresentação interpreta campos em pt-BR. As regras de domínio revalidam cada operação. O programa usa um mutex por caminho de banco para evitar duas interfaces sobre o mesmo arquivo. As leituras e gravações longas usadas pelas telas são despachadas para tarefas em segundo plano.

Desktop, Domain, Data e Reports formam a aplicação. Tests referencia as camadas de domínio, persistência e exportação. A solução usa .NET 10 LTS, WPF nativo, Microsoft.Data.Sqlite 10.0.15, ClosedXML 0.105.0 e PDFsharp 6.2.4. As versões estão nos projetos e nos arquivos packages.lock.json. A licença MIT da versão 6.2.4 de PDFsharp consta do pacote restaurado. Licencas.txt contém o inventário distribuído, licenças e avisos do runtime e do WiX utilizado para o instalador.

## Banco e relacionamentos

As migrações 001 e 002 são recursos da biblioteca Data. O banco tem application_id próprio, user_version, foreign_keys e testes de integridade. A migração da versão 1 cria um backup verificável antes de aplicar as alterações. Novas migrações devem preservar a abertura de cópias históricas e incluir um teste com banco real da versão anterior.

| Grupo | Relações e registros |
|---|---|
| Cadastros | party diferencia clientes e fornecedores. material e material_supplier definem unidade-base e fornecimento. product representa cada variante ou base reutilizável. |
| Aquisição | purchase registra uma linha de recebimento por operação. rawlot identifica a entrada física. rawmove preserva o movimento, o valor e o evento. |
| Ficha | version pertence a product. component referencia material ou uma versão de base anterior. stage identifica tempos, precedência e equipamento. |
| Produção | job congela a versão e pode apontar para sale. slot identifica os intervalos de recursos. batch registra rendimento, custos e horas. laborblock guarda os intervalos de tempo informados. finished carrega o saldo e os valores residuais. |
| Comercial | sale tem itens em saleitem. reservation separa quantidades de finished. finishedmove vincula lotes e itens entregues ou devolvidos. |
| Financeiro | bill controla vencimento e valor liquidado. journal registra competência, caixa e dimensões de análise em colunas próprias. allocation referencia a despesa fixa de origem. recurrence impede duplicação mensal. attachment armazena o comprovante no próprio banco. |
| Controle | rate guarda vigências. closing bloqueia meses fechados. audit possui token único por operação. adjustment preserva as versões anterior e posterior das edições de cadastro. |
| Simulações | scenario guarda revisão, origem, data, snapshot serializado, hipóteses e resultados. O serviço de projeção grava somente a versão do cenário e o seu evento de auditoria. |

Os identificadores das tabelas dinâmicas de consulta ou edição vêm do código da aplicação. Valores de usuário são parâmetros SQL. Operações transacionais abrem conexão curta e transação de escrita imediata. Falhas revertem inclusive a auditoria da tentativa. Duplo envio é tratado por comando em execução, token único e transições de estado. O fechamento de uma ordem é único por job. As consultas tabulares por período utilizam índices e páginas de 100 registros. Algumas consultas derivadas calculam o conjunto do período antes de filtrar e paginar.

## Precisão e custeio

A fronteira financeira converte decimal em centavos Int64 com MidpointRounding.AwayFromZero. Quantidades utilizam milionésimos da unidade-base. A precisão máxima é de seis casas decimais em quantidade. Tarifas, densidade e percentuais intermediários utilizam decimal e, quando persistidos com escala variável, texto no formato invariável. As somas de dinheiro em SQL envolvem inteiros. Conversões e operações que excedem o limite de representação abortam a transação. O teto aritmético de um saldo em centavos é aproximadamente 92 quadrilhões de reais e os cálculos intermediários também estão sujeitos aos limites de decimal. Arquivos Excel exportam números na precisão suportada pelo formato de planilha.

A média móvel é o valor residual total do insumo dividido pela quantidade residual. O custo estimado por grama mantém a precisão intermediária. A baixa reconhece centavos proporcionais ao volume retirado. O último movimento esgota exatamente o valor residual. FEFO determina qual lote físico sai. O custo de baixa de matéria-prima é a média do insumo, inclusive quando o operador seleciona um lote específico.

A versão de base reutilizável é explodida nos ingredientes quando utilizada. Bases são preparações virtuais da ficha. O sistema agrega a demanda antes de arredondar embalagens. O custo das unidades acabadas vem do lote efetivamente produzido. O rendimento real absorve o custo total da produção. O custo de produção separa variável, fixo apropriado e remuneração econômica do proprietário. Cada saída carrega a parcela residual correspondente. A devolução integral utiliza os valores históricos do movimento de venda.

## Competência, caixa e indicadores

- Receita bruta contabiliza entrega e outras receitas registradas. O orçamento, pedido, sinal e pagamento isolados têm efeito próprio.
- Receita líquida corresponde ao bruto menos descontos e tributos configurados. Contribuição corresponde ao líquido menos CPV variável, taxas e despesas variáveis.
- Resultado gerencial corresponde à contribuição menos CPV fixo e despesas, mais o fixo transferido ao estoque no período. A apropriação vincula uma despesa ao lote pelo montante informado. A soma de rateios respeita o saldo da despesa.
- Resultado econômico subtrai a remuneração imputada às peças vendidas. A falta de uma taxa necessária deixa o resultado econômico indeterminado. Retiradas são movimentações patrimoniais. O proprietário deve classificar seu próprio pagamento como retirada ao usar custo econômico imputado.
- A aquisição do ativo pode gerar título a pagar. A depreciação linear mensal é reconhecida explicitamente e respeita o custo depreciável, a quantidade de parcelas e a unicidade por mês.
- A margem por hora divide a contribuição pelas horas ativas atribuídas às unidades vendidas. A consulta de lote distribui os valores comerciais do mesmo produto em um pedido pela quantidade entregue por lote. A consulta de recurso apresenta a contribuição do lote por hora agendada atribuída às vendas. Um lote que utiliza dois recursos aparece em ambos. Esses índices são lidos individualmente.
- Estoques de abertura e encerramento reconciliam valores pela data dos movimentos. Giro a custo usa consumo produtivo ou CPV líquido dividido pela média dos estoques inicial e final. A posição atual de estoque, reservas ou pendências é identificada nas consultas.
- Preço pela margem é custo variável dividido por um menos a soma das deduções e da margem-alvo. Preço por markup multiplica o custo por um mais o acréscimo antes de descontar as deduções. Equilíbrio em unidades usa o teto de fixos dividido por contribuição unitária positiva.
- Em cenários de mix, equilíbrio em receita divide o fixo pela taxa de contribuição do mix. A meta acrescenta o lucro pretendido ao numerador. Caixa projetado aplica os prazos declarados a fluxos uniformemente distribuídos no horizonte e, por opção, inclui compromissos abertos congelados no snapshot.

## Planejamento e política de tempo

As estimativas consideram o número de ciclos e as bases necessárias. Etapas com recurso comum respeitam sua ocupação no cálculo de duração da ficha. O tempo ativo tem um operador. A espera imputável corresponde ao tempo decorrido ainda não coberto por atividade. A estimativa trata os ciclos de fornadas como consecutivos. A agenda permite programar etapas concorrentes e apresenta conflitos. O usuário faz a atribuição de horas reais. Intervalos datados impedem sobreposições com outros intervalos lançados. Horas totais sem intervalos exigem rateio manual pelo operador. A energia estimada usa somente tarifas e consumos cadastrados. Energia efetivamente apropriada integra o custo direto confirmado do lote.

## Distribuição, recuperação e limites

O instalador WiX Burn inclui um MSI por usuário. O executável é uma publicação win-x64 autocontida em arquivo único com extração local das bibliotecas nativas. O banco e os backups ficam fora da pasta de binários. O aplicativo opera sem conexão. O pacote usa as permissões normais do usuário do Windows. Backups .ga contêm o banco SQLite consistente, manifesto e SHA-256. Comprovantes de até 32 MB ficam no banco e acompanham o backup. A restauração verifica o arquivo, protege a situação existente e troca o banco local. Na falha da verificação posterior, recupera o anterior.

A devolução comercial disponível é integral por pedido. A baixa de matéria-prima e produto acabado considera seis casas em quantidade, e produtos e embalagens indivisíveis exigem peças inteiras nos fluxos comerciais. Cada entrada de compra representa um insumo. Uma nota com vários insumos exige lançamentos individuais e distribuição do frete entre eles pelo operador. Os períodos de validade e critérios tributários dependem de informação do negócio. O programa produz apurações gerenciais. A evidência de execução e os limites dos ensaios desta distribuição estão no registro de validação.
