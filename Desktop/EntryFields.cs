namespace Artesanal.Desktop;

internal static class EntryFields
{
    public static List<Pick> Categories(Session s,string form)
    {
        var (scope,sql,defaults)=form switch{
            "Produto"=>(form,"SELECT category FROM product",new[]{"Pães","Bolos","Doces","Salgados","Massas"}),
            "Insumo"=>(form,"SELECT category FROM material",new[]{"Farinhas","Laticínios","Ovos","Frutas","Temperos","Embalagens"}),
            "Equipamento"=>(form,"SELECT category FROM equipment",new[]{"Preparo","Cocção","Refrigeração","Pesagem"}),
            _=>("Lançamento","SELECT category FROM recurring UNION SELECT category FROM journal WHERE kind IN ('Despesa fixa','Despesa variável','Extraordinária','Investimento','Outras receitas','Mão de obra paga','Retirada','Aporte')",new[]{"Aluguel","Energia","Transporte","Serviços","Manutenção"})};
        var stored=s.Rows(sql+" UNION SELECT value FROM preference WHERE key LIKE $0","category:"+scope+":%").Select(r=>r.S("category").Trim());
        return defaults.Concat(stored).Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Select(x=>new Pick(defaults.Contains(x)?1:null,x)).ToList();
    }

    public static bool Monetary(string field)=>field is "Preço manual" or "Preço total" or "Desconto" or "Frete" or "Taxas" or "Pago agora" or "Valor da entrada" or "Custo direto adicional" or "Fixo a apropriar" or "Desconto geral" or "Custo de entrega" or "Sinal" or "Custo do ajuste" or "Valor" or "Liquidado agora" or "Tarifa" or "Valor do ativo" or "Residual" or "Hora ativa" or "Hora passiva" or "Fixos do período" or "Investimento inicial" or "Capital de giro" or "Meta de lucro" or "Variável por unidade" or "Fixo do período" or "Energia por fornada" or "Preço unitário" or "Desconto em R$" or "Preço base" or "Custo base por unidade" or "Energia por lote";

    public static string Caption(string key)=>Locale.T(key switch{
        "Demanda"=>"Quantidade a produzir","Volume"=>"Quantidade prevista de venda","Capacidade"=>"Capacidade por operação",
        "Tarifa"=>"Tarifa de energia","Consumo"=>"Consumo de energia","Ocupação por unidade"=>"Posições de freezer por unidade",
        "Capacidade do freezer"=>"Capacidade do freezer (posições)","Residual"=>"Valor residual","Desconto em R$"=>"Desconto em valor",
        "Ativas por lote"=>"Horas ativas por lote","Passivas por lote"=>"Horas passivas por lote","Intervalo de backup"=>"Intervalo de backup (dias)",
        _=>key});
}
