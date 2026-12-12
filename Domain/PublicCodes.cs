using System.Globalization;
namespace Artesanal;

public static class PublicCodes
{
    public static string Format(string prefix,long id)=>prefix+id.ToString("D3",CultureInfo.InvariantCulture);
    public static string Display(string view,string field,long id)=>Prefix(view,field) is string prefix?Format(prefix,id):id.ToString(CultureInfo.InvariantCulture);
    public static string? Prefix(string view,string field)=>field switch{
        "Código"=>view switch{
            "Produtos"=>"PR","Insumos"=>"IN","Clientes"=>"CL","Fornecedores"=>"FO","Equipamentos"=>"EQ",
            "Movimentos de insumos"=>"MI","Movimentos de produtos"=>"MP","Reservas"=>"RS","Recorrências"=>"RC",
            "Disponibilidade"=>"DP","Taxas do proprietário"=>"TX","Cenários"=>"SC",_=>null},
        "Ficha"=>"FT","Pedido"=>"PD","OP"=>"OP","Compra"=>"CP","Título"=>"TI","Lançamento"=>"LC",
        "Evento" or "Auditoria"=>"EV","Agendamento"=>"AG","Vínculo"=>"VF","Item"=>"IT",
        "Lote" when view is "Lotes de insumos" or "Movimentos de insumos"=>"LI",
        "Lote" when view is "Lotes acabados" or "Movimentos de produtos" or "Reservas"=>"LP",_=>null};
}
