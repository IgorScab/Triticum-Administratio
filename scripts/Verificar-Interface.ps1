param([Parameter(Mandatory)][string]$Exe,[Parameter(Mandatory)][string]$PastaQA)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class GaDialog {
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp);
}
'@
$Exe=(Resolve-Path -LiteralPath $Exe).Path
$PastaQA=[IO.Path]::GetFullPath($PastaQA)
if(Test-Path (Join-Path $PastaQA 'negocio.sqlite')){throw 'Use uma pasta QA nova.'}
New-Item -ItemType Directory -Force $PastaQA | Out-Null
$proc=Start-Process -FilePath $Exe -ArgumentList ('--dados "{0}"' -f $PastaQA) -WindowStyle Hidden -PassThru
function Busca($root,$prop,$value){
    $cond=[System.Windows.Automation.PropertyCondition]::new($prop,$value)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
}
function Esperar($root,$prop,$value){
    $end=(Get-Date).AddSeconds(15)
    do{$elem=Busca $root $prop $value;if($elem){return $elem};Start-Sleep -Milliseconds 150}while((Get-Date) -lt $end)
    throw "Controle ausente: $value"
}
$name=[System.Windows.Automation.AutomationElement]::NameProperty
$type=[System.Windows.Automation.AutomationElement]::ControlTypeProperty
$desktop=[System.Windows.Automation.AutomationElement]::RootElement
$pidprop=[System.Windows.Automation.AutomationElement]::ProcessIdProperty
function Controle($parent,$caption,$controlType){
    $c1=[System.Windows.Automation.PropertyCondition]::new($name,$caption)
    $c2=[System.Windows.Automation.PropertyCondition]::new($type,$controlType)
    $criteria=[System.Windows.Automation.AndCondition]::new($c1,$c2)
    $end=(Get-Date).AddSeconds(12)
    do{$el=$parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$criteria);if($el){return $el};Start-Sleep -Milliseconds 100}while((Get-Date) -lt $end)
    throw "Controle $caption ($controlType) ausente."
}
function Pagina($title){
    (Esperar $nav $name $title).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}
function Botao($parent,$caption){Acionar (Controle $parent $caption ([System.Windows.Automation.ControlType]::Button))}
function Formulario($parent,$caption){
    $null=Botao $parent $caption
    return (Esperar $parent $type ([System.Windows.Automation.ControlType]::Window))
}
function Texto($parent,$field,$v){if($field -in 'Conta','Meio','Origem','Destino'){(Controle $parent $field ([System.Windows.Automation.ControlType]::ComboBox)).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($v);return};(Controle $parent $field ([System.Windows.Automation.ControlType]::Edit)).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($v)}
function Escolha($parent,$field,$v){
    $combo=Controle $parent $field ([System.Windows.Automation.ControlType]::ComboBox)
    $expand=$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $expand.Expand()
    $item=Controle $combo $v ([System.Windows.Automation.ControlType]::ListItem)
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    if($expand.Current.ExpandCollapseState -eq [System.Windows.Automation.ExpandCollapseState]::Expanded){$expand.Collapse()}
}
function Confirmar($parent,$id){
    $button=Esperar $parent ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) $id
    $hwnd=$button.Current.NativeWindowHandle
    if($hwnd -eq 0){$button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()}
    else{$null=[GaDialog]::PostMessage([IntPtr]$hwnd,0xF5,[IntPtr]::Zero,[IntPtr]::Zero)}
}
function Gravar($form,[bool]$confirm=$false){
    Botao $form 'Salvar'
    if($confirm){
        $end=(Get-Date).AddSeconds(8);$yes=$null
        do{$yes=Busca $form ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) '6';if(!$yes){Start-Sleep -Milliseconds 100}}while(!$yes -and (Get-Date) -lt $end)
        if(!$yes){throw 'Confirmação da operação não encontrada.'}
        $handle=$yes.Current.NativeWindowHandle
        if($handle -ne 0){$null=[GaDialog]::PostMessage([IntPtr]$handle,0xF5,[IntPtr]::Zero,[IntPtr]::Zero)}else{$yes.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()}
    }
    $end=(Get-Date).AddSeconds(10)
    do{$still=$null -ne (Busca $main $type ([System.Windows.Automation.ControlType]::Window));if($still){Start-Sleep -Milliseconds 100}}while($still -and (Get-Date) -lt $end)
    if($still){throw ('Formulário permaneceu aberto: '+$form.Current.Name)}
}
function Acionar($elem){
    $button=$elem
    while($button -and !$button.Current.IsEnabled){Start-Sleep -Milliseconds 80}
    while($button -and $button.Current.ControlType -ne [System.Windows.Automation.ControlType]::Button){$button=[System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($button)}
    if(!$button){throw "Botão esperado: $($elem.Current.Name)"}
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
try{
    $end=(Get-Date).AddSeconds(25)
    do{$proc.Refresh();if($proc.HasExited){throw 'Aplicativo encerrou durante a inicialização.'};Start-Sleep -Milliseconds 200}while(($proc.MainWindowHandle -eq 0 -or $proc.MainWindowTitle -ne 'Triticum') -and (Get-Date) -lt $end)
    $main=[System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
    $nav=Esperar $main $name 'Navegação principal'
    foreach($title in @('Visão geral','Produtos','Fichas e receitas','Insumos','Estoque','Produção','Encomendas','Financeiro','Indicadores','Simulações','Relatórios','Equipamentos','Registros')){
        $li=Esperar $nav $name $title
        $li.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $null=Esperar $main $name 'Aplicar'
        Write-Output "Navegação: $title"
    }
    Botao $main 'Recolher menu'
    Botao $main 'Mostrar menu'
    $settings=Formulario $main 'Configurações'
    $manual=Formulario $settings 'Manual do usuário'
    Texto $manual 'Pesquisar no manual' 'meio de pagamento'
    $null=Controle $manual 'Conta e meio de pagamento' ([System.Windows.Automation.ControlType]::ListItem)
    $manual.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Write-Output 'Menu recolhido e reaberto. Manual nativo pesquisável validado.'
    $null=Controle $settings 'Taxas horárias' ([System.Windows.Automation.ControlType]::Button)
    $null=Controle $settings 'Desinstalar aplicativo' ([System.Windows.Automation.ControlType]::Button)
    $prefs=Formulario $settings 'Preferências'
    Botao $prefs 'Cancelar'
    Botao $settings 'Fechar'
    Write-Output 'Configurações em janela própria e preferências acessíveis.'
    Pagina 'Clientes e fornecedores'
    $client=Formulario $main 'Cliente';Texto $client 'Nome' 'Cliente QA';Gravar $client
    $supplier=Formulario $main 'Fornecedor';Texto $supplier 'Nome' 'Fornecedor QA';Gravar $supplier
    Write-Output 'Cliente e fornecedor salvos nos próprios formulários.'
    $li=Esperar $nav $name 'Insumos'
    $li.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Acionar (Controle $main 'Insumo' ([System.Windows.Automation.ControlType]::Button))
    $dialog=Esperar $main $type ([System.Windows.Automation.ControlType]::Window)
    $box=Controle $dialog 'Nome' ([System.Windows.Automation.ControlType]::Edit)
    $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Farinha de validação')
    (Controle $dialog 'Categoria' ([System.Windows.Automation.ControlType]::ComboBox)).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Categoria especial QA')
    Acionar (Controle $dialog 'Salvar' ([System.Windows.Automation.ControlType]::Button))
    $null=Esperar $main $name 'Farinha de validação'
    Write-Output 'Cadastro e exibição de insumo pela interface: aprovado.'
    $extra=Formulario $main 'Insumo'
    Escolha $extra 'Categoria' 'Categoria especial QA'
    Texto $extra 'Nome' 'Ovos QA'
    Gravar $extra
    foreach($first in 'Farinha de validação','Ovos QA','Farinha de validação'){
        $header=Controle $main 'Código' ([System.Windows.Automation.ControlType]::HeaderItem)
        $header.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $other=if($first -eq 'Ovos QA'){'Farinha de validação'}else{'Ovos QA'}
        $until=(Get-Date).AddSeconds(6)
        do{Start-Sleep -Milliseconds 120;$a=Esperar $main $name $first;$b=Esperar $main $name $other}while($a.Current.BoundingRectangle.Top -ge $b.Current.BoundingRectangle.Top -and (Get-Date) -lt $until)
        if($a.Current.BoundingRectangle.Top -ge $b.Current.BoundingRectangle.Top){throw 'Cabeçalho não ordenou a grade.'}
    }
    Write-Output 'Três cliques em Código validados.'
    $cell=Esperar $main $name 'Ovos QA'
    $walker=[System.Windows.Automation.TreeWalker]::ControlViewWalker
    while($cell -and $cell.Current.ControlType.ProgrammaticName -ne 'ControlType.DataItem'){$cell=$walker.GetParent($cell)}
    $cell.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Botao $main 'Inativar'
    Botao (Esperar $main $name 'Inativar · 1 de 3') 'Cancelar'
    $null=Esperar $main $name 'Ovos QA'
    Botao $main 'Inativar'
    Botao (Esperar $main $name 'Inativar · 1 de 3') 'Avançar'
    $phrase=Esperar $main $name 'Inativar · 2 de 3'
    Texto $phrase 'Frase de confirmação' 'CONFIRMAR'
    Botao $phrase 'Continuar'
    Botao (Esperar $main $name 'Inativar · 3 de 3') 'Inativar'
    $until=(Get-Date).AddSeconds(10)
    while((Busca $main $name 'Ovos QA') -and (Get-Date) -lt $until){Start-Sleep -Milliseconds 100}
    if(Busca $main $name 'Ovos QA'){throw 'Cadastro continuou na grade.'}
    $filter=Controle $main 'Mostrar inativos' ([System.Windows.Automation.ControlType]::CheckBox)
    $toggle=$filter.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    $toggle.Toggle();$null=Esperar $main $name 'Ovos QA';$toggle.Toggle()
    Write-Output 'Exclusão pela linha selecionada: cancelar preservou Ovos QA; confirmar ocultou o cadastro inativo.'
    $form=Formulario $main 'Compra'
    Escolha $form 'Insumo' 'Farinha de validação (g)'
    Escolha $form 'Fornecedor' 'Fornecedor QA'
    Texto $form 'Embalagem comercial' 'Pacote'
    Texto $form 'Quantidade comercial' '1'
    Texto $form 'Conteúdo por embalagem' '5'
    Escolha $form 'Unidade do conteúdo' 'kg'
    Texto $form 'Preço total' '100'
    Texto $form 'Nome da conta a pagar' 'Fatura Farinha QA'
    Gravar $form
    Write-Output 'Compra a prazo de 5 kg registrada pela interface.'
    $second=Formulario $main 'Compra'
    Escolha $second 'Insumo' 'Farinha de validação (g)'
    Escolha $second 'Fornecedor' 'Fornecedor QA'
    Texto $second 'Embalagem comercial' 'Pacote'
    Texto $second 'Quantidade comercial' '1'
    Texto $second 'Conteúdo por embalagem' '5000'
    Texto $second 'Preço total' '125'
    Gravar $second
    $chart=Formulario $main 'Gráfico de preços'
    $null=Esperar $chart $name 'Custo de aquisição (R$/g)'
    $firstMark=Esperar $chart $name '#1'
    $lastMark=Esperar $chart $name '#2'
    if($firstMark.Current.BoundingRectangle.Left -ge $lastMark.Current.BoundingRectangle.Left){throw 'Compras no mesmo dia ficaram sobrepostas.'}
    Write-Output 'Primeira compra à esquerda e segunda compra do mesmo dia em posição distinta.'
    $chart.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Write-Output 'Gráfico identifica compra, data e unidade-base.'
    Pagina 'Produtos'
    $form=Formulario $main 'Produto'
    Texto $form 'Nome' 'Brioche QA'
    Texto $form 'Preço manual' '30'
    Gravar $form
    Pagina 'Fichas e receitas'
    $form=Formulario $main 'Ficha técnica'
    Escolha $form 'Produto ou base' 'Brioche QA'
    Texto $form 'Rendimento' '6'
    Texto $form 'Capacidade da fornada' '6'
    $line=Formulario $form 'Adicionar • Composição'
    Escolha $line 'Insumo' 'Farinha de validação (g)'
    Texto $line 'Quantidade' '600'
    Botao $line 'Aplicar'
    Gravar $form
    $book=Formulario $main 'Abrir ficha'
    $null=Esperar $book $name 'Brioche QA'
    $tab=Controle $book 'Modo de preparo' ([System.Windows.Automation.ControlType]::TabItem)
    $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $editor=Esperar $book $type ([System.Windows.Automation.ControlType]::Edit)
    $editor.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue("Misture a massa. Asse até dourar.")
    Botao $book 'Salvar'
    $book.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    $book=Formulario $main 'Abrir ficha'
    Escolha $book 'Ficha' 'Brioche QA'
    (Controle $book 'Modo de preparo' ([System.Windows.Automation.ControlType]::TabItem)).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $editor=Esperar $book $type ([System.Windows.Automation.ControlType]::Edit)
    if($editor.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ne 'Misture a massa. Asse até dourar.'){throw 'Modo de preparo não persistiu na ficha.'}
    $book.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    $form=Formulario $main 'Precificar'
    Escolha $form 'Ficha' 'Brioche QA'
    Texto $form 'Energia por fornada' '0'
    $price=Formulario $form 'Calcular'
    $null=Esperar $price $name 'Custo variável do lote'
    $null=Esperar $price $name 'Detalhes do cálculo'
    $price.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Pagina 'Estoque'
    Botao $main 'Gráfico de estoque'
    $null=Esperar $main $name 'Saldo físico'
    Botao $main 'Voltar à tabela'
    Write-Output 'Ficha consultada, preparo atualizado na ficha, precificação e gráfico de estoque abertos.'
    Pagina 'Produção'
    $form=Formulario $main 'Ordem de produção'
    Escolha $form 'Ficha' 'Brioche QA'
    Texto $form 'Demanda' '18'
    $null=Esperar $form $name 'Quantidade a produzir (un) *'
    Gravar $form
    $form=Formulario $main 'Concluir produção'
    Escolha $form 'Ordem' 'OP 1 • Brioche QA'
    Texto $form 'Rendimento real' '18'
    Texto $form 'Horas ativas' '3'
    Texto $form 'Horas passivas' '2'
    Gravar $form $true
    Write-Output 'Ordem escalada para 18 unidades e produção concluída pela interface.'
    Pagina 'Encomendas'
    $form=Formulario $main 'Pedido'
    Escolha $form 'Cliente' 'Cliente QA'
    Texto $form 'Sinal' '10'
    Texto $form 'Conta' 'Caixa'
    Texto $form 'Meio' 'PIX'
    $line=Formulario $form 'Adicionar • Itens'
    Escolha $line 'Produto' 'Brioche QA'
    $autoPrice=(Controle $line 'Preço unitário' ([System.Windows.Automation.ControlType]::Edit)).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    if($autoPrice -ne '30,00'){throw "Preço do produto não foi preenchido: $autoPrice"}
    Texto $line 'Preço unitário' '29,50'
    Texto $line 'Quantidade' '4'
    Botao $line 'Aplicar'
    Gravar $form
    $form=Formulario $main 'Situação do pedido'
    Escolha $form 'Pedido' 'Pedido 1 • Confirmado'
    Escolha $form 'Situação' 'Pronto'
    Gravar $form
    $form=Formulario $main 'Entregar'
    Escolha $form 'Pedido' 'Pedido 1 • Pronto'
    $null=Esperar $form $name 'Brioche QA • pedido 4 un • reservado para este pedido 4 un • livre 14 un • falta 0 un'
    $due=(Controle $form 'Vencimento do cliente' ([System.Windows.Automation.ControlType]::Edit)).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current
    if(!$due.IsReadOnly -or !$due.Value){throw 'Vencimento do cliente não foi apresentado para consulta.'}
    if(Busca $form $name 'Vencimento dos encargos'){throw 'Vencimento de encargos visível no pedido sem encargos.'}
    Gravar $form $true
    Write-Output 'Pedido com sinal e entrega registrados pela interface.'
    Pagina 'Financeiro'
    $form=Formulario $main 'Liquidar conta'
    $combo=Controle $form 'Título' ([System.Windows.Automation.ControlType]::ComboBox)
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    $items=$combo.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new($type,[System.Windows.Automation.ControlType]::ListItem))
    $it=$items|Where-Object {$_.Current.Name -like 'Pagar • Fatura Farinha QA • #1*'}|Select-Object -First 1
    if(!$it){throw 'Fatura nomeada não foi encontrada.'}
    $it.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    if((Controle $form 'Valor' ([System.Windows.Automation.ControlType]::Edit)).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ne '100,00'){throw 'Saldo não preenchido.'}
    Texto $form 'Valor' '20';Texto $form 'Conta' 'Caixa personalizado';Escolha $form 'Meio' 'PIX';Gravar $form
    $null=Esperar $main $name 'R$ 80,00'
    Write-Output 'Título nomeado, saldo automático e pagamento parcial validados.'
    Pagina 'Registros'
    Escolha $main 'Operação' 'Pedido'
    Texto $main 'Pesquisar' 'PEDIDO 1'
    $null=Esperar $main $name '1 registro(s) nesta página'
    $null=Esperar $main $name 'Pedido 1'
    Texto $main 'Pesquisar' 'Registro inexistente XYZ'
    $null=Esperar $main $name 'Nenhum registro para esta consulta.'
    Write-Output 'Filtro de operação e busca imediata na auditoria validados.'
    Pagina 'Visão geral'
    $null=Esperar $main $name 'R$ 118,00'
    $null=Esperar $main $name 'Entradas de caixa'
    $null=Esperar $main $name 'Saídas de caixa'
    $chart=Formulario $main 'Gráficos de caixa'
    foreach($series in 'Saídas de caixa','Variação de caixa','Saldo de caixa','Entradas de caixa'){Escolha $chart 'Gráficos de caixa' $series}
    $chart.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Write-Output 'Receita líquida de R$ 118,00 exibida no painel.'
    Pagina 'Calendário geral'
    $null=Esperar $main $name 'Entregue · #1 · Cliente QA'
    Escolha $main 'Categoria' 'Financeiro'
    $null=Esperar $main $name 'Pagar · Fatura Farinha QA · Aberto · R$ 80,00'
    Botao $main 'Próxima'
    Botao $main 'Hoje'
    Pagina 'Visão geral'
    $null=Esperar $main $name 'R$ 118,00'
    Write-Output 'Calendário integrado, filtros, navegação e retorno ao painel validados.'

}catch{Write-Output $_.ScriptStackTrace;throw}finally{if(!$proc.HasExited){$null=$proc.CloseMainWindow();if(!$proc.WaitForExit(5000)){$proc.Kill()}}}
