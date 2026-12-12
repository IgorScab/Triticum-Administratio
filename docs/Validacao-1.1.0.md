# Gestão Artesanal 1.1.0 para Windows 11 x64

## Atualização

Feche o aplicativo antes de atualizar. Se instalou pelo Setup, execute o instalador da versão 1.1.0 com o mesmo usuário do Windows. Se usa o portátil, abra o novo executável. A versão 1.1.0 utiliza o mesmo diretório de dados e o mesmo esquema SQLite 2 da versão 1.0.0.

## Como usar as alterações

- Na consulta **Insumos**, selecione o insumo e clique em **Excluir**. A confirmação identifica o registro pelo nome e código. A exclusão de um cadastro sem uso libera o nome para cadastro posterior.
- A ação ao lado da consulta também está disponível para produtos, pessoas, equipamentos, fichas, cenários, recorrências, taxas, disponibilidades, agendamentos, vínculos de fornecimento e comprovantes. Uma referência histórica pode impedir a exclusão. A mensagem indica a alternativa aplicável.
- Para operações, o botão apresenta a correção própria da linha. Por exemplo, **Estornar compra**, **Liberar reserva** e **Cancelar ou devolver**. O estorno de uma compra integralmente disponível cancela o título e reverte sua entrada. Pagamentos devem ser estornados antes. Uma baixa posterior que usou o custo médio impede essa correção. Entradas de auditoria e movimentos históricos preservam sua identificação.
- Abra **Configurações** no rodapé do menu para acessar preferências, taxas horárias, disponibilidade, backup, restauração, diagnóstico e desinstalação. **Registros** reúne as consultas de auditoria, fechamentos, taxas e disponibilidade.
- No **Gráfico de preços**, o eixo vertical indica o custo por unidade do insumo. A primeira compra aparece à esquerda. O eixo horizontal usa uma posição por compra, com data e código. A distribuição horizontal indica a sequência, inclusive quando há várias compras no mesmo dia. O ponteiro e as setas esquerda e direita permitem consultar cada valor.
- Em **Configurações → Desinstalar aplicativo**, a instalação convencional abre o desinstalador registrado no Windows. Para a edição portátil, confirmar fecha o aplicativo e move aquele executável para a Lixeira. Dados e backups ficam na pasta do negócio.

## Verificações desta build

- **31 testes xUnit aprovados**, sem falhas ou testes ignorados. A execução incluiu os 24 testes existentes e sete testes de regressão para exclusões, vínculos, estornos e gráfico com mais de cem compras. O executor xUnit foi chamado no mesmo processo porque o transporte local entre VSTest e testhost expirou nesta sessão.
- A automação do Windows percorreu os módulos e abriu a janela de configurações e o editor de preferências. Cadastrou dois insumos, selecionou um deles, cancelou a exclusão, verificou que a linha continuava disponível, confirmou a exclusão e verificou sua retirada da grade.
- Duas compras do mesmo insumo no mesmo dia apareceram em posições horizontais distintas, identificadas pelos códigos #1 e #2. A unidade exibida foi R$/g. A captura do gráfico foi inspecionada. O ensaio continuou até a produção, o pedido com sinal, a entrega e a conferência de R$ 120,00 de receita no painel.
- Uma cópia do banco de QA gerado pela versão 1.0.0 foi aberta na nova publicação. O painel apresentou a receita esperada. Cancelar a desinstalação portátil preservou a aplicação. Confirmar removeu o executável descartável. O banco conservou o mesmo SHA-256 e o backup continuou acessível.
- A instalação e desinstalação convencionais pelo serviço Windows Installer não foram executadas no perfil do usuário. A validação de distribuição verifica as versões do Setup e do MSI, os códigos de atualização e a igualdade de conteúdo entre o executável empacotado e a publicação testada.

O pacote de QA contém a saída individual dos testes, os registros de interface e atualização, a captura do gráfico e a identificação do pacote final.
