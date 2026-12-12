using Microsoft.Data.Sqlite;
using static Artesanal.Rules;
namespace Artesanal;

public sealed record RemovalSpec(string Table,string Key,string Label,string Verb="Excluir");
public sealed partial class Business
{
    public static readonly IReadOnlyDictionary<string,RemovalSpec> Removable=new Dictionary<string,RemovalSpec>{
        ["Insumos"]=new("material","Código","Nome","Inativar"),["Produtos"]=new("product","Código","Nome","Inativar"),
        ["Clientes"]=new("party","Código","Nome","Inativar"),["Fornecedores"]=new("party","Código","Nome","Inativar"),
        ["Equipamentos"]=new("equipment","Código","Nome","Inativar"),["Fichas"]=new("version","Ficha","Produto"),
        ["Recorrências"]=new("recurring","Código","Descrição"),["Cenários"]=new("scenario","Código","Cenário"),
        ["Disponibilidade"]=new("availability","Código","Início"),["Taxas do proprietário"]=new("rate","Código","Vigência"),
        ["Agenda"]=new("slot","Agendamento","Etapa"),["Vínculos de fornecimento"]=new("material_supplier","Vínculo","Fornecedor"),
        ["Comprovantes"]=new("attachment","Lançamento","Arquivo"),["Pedidos"]=new("sale","Pedido","Situação","Cancelar ou devolver"),
        ["Ordens"]=new("job","OP","Produto","Cancelar ordem"),["Compras"]=new("purchase","Compra","Insumo","Estornar compra"),
        ["Reservas"]=new("reservation","Código","Produto","Liberar reserva"),["Livro gerencial"]=new("journal","Lançamento","Operação","Estornar lançamento"),
        ["Extrato"]=new("journal","Lançamento","Operação","Estornar lançamento")
    };
    public string Remove(string view,long id,string token,bool permanent=false)
    {
        Require(Removable.ContainsKey(view) && id>0,"Selecione um registro da consulta.");
        var rule=Removable[view];
        Require(!permanent || rule.Verb=="Inativar","Este tipo de registro não admite exclusão de cadastro inativo.");
        return Db.Write((permanent?"Excluir definitivamente":rule.Verb)+" • "+view,s=>{
            var key=rule.Table switch{"attachment"=>"journal","material_supplier"=>"rowid",_=>"id"};
            var row=s.One($"SELECT * FROM {rule.Table} WHERE {key}=$0",id);
            var args=new Input{["Data"]=Iso(s.Today),["Motivo"]="Correção de cadastro pelo proprietário"};
            string reference=view+" #"+id;
            if(rule.Verb=="Inativar"){
                if(rule.Table=="party")Require(row.S("kind")==(view=="Clientes"?"Cliente":"Fornecedor"),"O tipo do cadastro mudou. Atualize a consulta.");
                if(!permanent){
                    Require(row.I("active")==1,"Este cadastro já está inativo.");
                    Save(s,rule.Table,id,new(){["active"]=0});return reference+" • inativado • "+row.S("name");
                }
                Require(row.I("active")==0,"Inative o cadastro antes da exclusão definitiva.");
                if(rule.Table=="material")s.Run("DELETE FROM material_supplier WHERE material=$0",id);
                if(rule.Table=="party")s.Run("DELETE FROM material_supplier WHERE supplier=$0",id);
                if(rule.Table=="product"){
                    var ficha=s.Num("SELECT code FROM recipe_identity WHERE product=$0",id);
                    if(ficha>0)ReserveCode(s,"recipe_identity",ficha);
                }
                if(rule.Table=="equipment")s.Run("DELETE FROM preference WHERE key=$0","capacity-unit:"+id);

            }
            switch(rule.Table){
                case "sale":
                    if(row.S("status")!="Orçamento"){
                        args["Pedido"]=id.ToString();return Cancel(s,args)+" • "+rule.Verb;
                    }
                    s.Run("DELETE FROM saleitem WHERE sale=$0",id);break;
                case "job":
                    if(row.S("status")!="Planejada"){args["Ordem"]=id.ToString();args["Situação"]="Cancelada";Require(row.S("status")!="Concluída","Esta ordem já gerou um lote. Corrija o estoque em Movimento de produto ou Movimento de insumo, conforme a divergência.");return JobStatus(s,args)+" • cancelada";}
                    s.Run("DELETE FROM slot WHERE job=$0",id);break;
                case "reservation":
                    Require(row.S("status")=="Ativa","Somente uma reserva ativa pode ser liberada.");s.Run("UPDATE reservation SET status='Liberada' WHERE id=$0",id);return reference+" • liberada";
                case "purchase":return UndoPurchase(s,row);
                case "journal":
                    if(row.S("kind")=="Liquidação"){args["Liquidação"]=id.ToString();return ReversePayment(s,args)+" • estorno";}
                    Require(row.S("kind") is "Despesa fixa" or "Despesa variável" or "Extraordinária" or "Mão de obra paga" or "Aporte" or "Retirada" or "Investimento" or "Outras receitas","Para vendas ou CPV, cancele ou devolva o pedido. Para transferências, registre o valor no sentido inverso. Consulte a operação de origem para os demais lançamentos.");
                    Require(row.N("bill")!=null && s.Num("SELECT settled FROM bill WHERE id=$0",row.N("bill"))==0,"Estorne primeiro a liquidação no extrato.");
                    args["Lançamento"]=id.ToString();return ReversePosting(s,args)+" • estorno";
                case "version":
                    // Delete the complete unused sheet so a hidden revision cannot reappear in the library.
                    var product=row.I("product");
                    Require(s.Num("SELECT EXISTS(SELECT 1 FROM version v WHERE v.product=$0 AND (EXISTS(SELECT 1 FROM job WHERE version=v.id) OR EXISTS(SELECT 1 FROM component WHERE base=v.id)))",product)==0,"Esta ficha está em uso por outra receita ou ordem. Use Arquivar ficha.");
                    s.Run("DELETE FROM component WHERE version IN (SELECT id FROM version WHERE product=$0 AND id<>$1)",product,id);
                    s.Run("DELETE FROM stage WHERE version IN (SELECT id FROM version WHERE product=$0 AND id<>$1)",product,id);
                    s.Run("DELETE FROM version WHERE product=$0 AND id<>$1",product,id);
                    s.Run("DELETE FROM component WHERE version=$0",id);s.Run("DELETE FROM stage WHERE version=$0",id);break;


                case "slot":Require(s.Num("SELECT count(*) FROM job WHERE id=$0 AND status IN ('Planejada','Liberada')",row.I("job"))>0,"Esta etapa pertence a uma ordem já iniciada ou encerrada.");break;
                case "rate":
                    Require(s.Num("SELECT count(*) FROM batch WHERE day>=$0 AND day<coalesce((SELECT min(effective) FROM rate WHERE effective>$0),'9999-12-31')",row.S("effective"))==0,"Esta vigência possui produção registrada. Cadastre uma nova taxa com outra vigência.");break;
            }
            try{s.Run($"DELETE FROM {rule.Table} WHERE {key}=$0",id);}
            catch(SqliteException ex) when(ex.SqliteExtendedErrorCode==787){
                throw new InvalidOperationException(rule.Table switch{


                    "product"=>"O produto está vinculado a uma ficha, pedido, lote ou lançamento. Consulte esses registros antes da exclusão.",
                    "material"=>"O insumo está vinculado a uma compra, lote ou ficha técnica. Consulte esses registros antes da exclusão.",
                    "party"=>"O cadastro está vinculado a pedidos ou compras. Consulte esses registros antes da exclusão.",
                    "equipment"=>"O equipamento está vinculado a etapas, agendamentos ou lançamentos. Consulte esses registros antes da exclusão.",
                    "version"=>"Esta ficha está em uso por outra receita ou ordem. Use Arquivar ficha.",
                    "scenario"=>"Outra versão usa este cenário como referência. Remova primeiro a versão dependente.",
                    _=>"O registro possui vínculos com o histórico. Consulte as operações relacionadas antes de fazer a correção."},ex);
            }
            // Reserve deleted public IDs so references in audit and scenario snapshots stay unambiguous.
            if(key=="id")ReserveCode(s,rule.Table,id);
            return reference+" • excluído"+(row.ContainsKey("name")?" • "+row.S("name"):"");
        },token);
    }
    static void ReserveCode(Session s,string table,long id)=>s.Run("INSERT INTO preference(key,value) VALUES($0,$1) ON CONFLICT(key) DO UPDATE SET value=CAST(max(CAST(preference.value AS INTEGER),CAST(excluded.value AS INTEGER)) AS TEXT)","removed-id:"+table,id.ToString());
    static string UndoPurchase(Session s,Row p)
    {
        var id=p.I("id");var today=s.Today;s.OpenPeriod(today);
        var bill=s.One("SELECT * FROM bill WHERE purchase=$0",id);Require(bill.I("void")==0,"Compra já estornada.");
        Require(bill.I("settled")==0,"Estorne primeiro os pagamentos desta compra no extrato.");
        var lot=s.One("SELECT * FROM rawlot WHERE purchase=$0",id);
        var entry=s.One("SELECT id FROM rawmove WHERE lot=$0 AND reason='Compra'",lot.I("id"));
        Require(lot.I("qty")==p.I("quantity") && s.Num("SELECT count(*) FROM rawmove WHERE lot=$0 AND id<>$1",lot.I("id"),entry.I("id"))==0,"O lote já teve movimentação. Registre uma devolução ou ajuste de insumo.");
        Require(s.Num("SELECT count(*) FROM rawmove m JOIN rawlot l ON l.id=m.lot WHERE l.material=$0 AND m.id>$1 AND m.qty<0 AND m.reason<>'Estorno de compra'",p.I("material"),entry.I("id"))==0,"Uma baixa posterior já usou o custo médio deste insumo. Registre uma devolução ao fornecedor.");
        RawChronology(s,p.I("material"),today);RawMove(s,lot.I("id"),today,-p.I("quantity"),-p.I("total"),"Estorno de compra");
        s.Run("UPDATE bill SET void=1 WHERE id=$0",bill.I("id"));return "Compra #"+id+" • estornada";
    }
}
