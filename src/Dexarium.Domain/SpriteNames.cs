namespace Dexarium.Domain;

// Explicit artwork names shared by engine observations, collection entries and
// the offline catalog. Unknown names retain their identity and fall back.
public static class SpriteNames
{
    public static string? Canonical(int species,string? form,bool visualAliases=true)
    {
        if(string.IsNullOrWhiteSpace(form))return null;
        string key=form.ToLowerInvariant().Replace(' ','-');
        if(species==201)return key switch{"!"=>"exclamation","?"=>"question",_=>key};
        if(species==25)return key switch {
            "ph.d." or "ph.d.-cap" or "phd-cap"=>"phd",
            "rock-star-cap"=>"rock-star","belle-cap"=>"belle","pop-star-cap"=>"pop-star",
            "libre-cap"=>"libre","cosplay-cap"=>"cosplay",
            "original" or "hoenn" or "sinnoh" or "unova" or "kalos" or "alola" or "partner" or "world"=>key+"-cap",_=>key
        };
        return (species,key) switch {
            (172,"spiky")=>"spiky-eared",(493,"???")=>"unknown",
            (550,"blue")=>"blue-striped",(550,"red")=>"red-striped",(550,"white")=>"white-striped",
            (678,"♀")=>"female",(678,"♂")=>"male",
            (649,"water")=>"douse",(649,"electric")=>"shock",(649,"fire")=>"burn",(649,"ice")=>"chill",
            (658,"active")=>"ash",(666,"poké-ball")=>"poke-ball",
            (718,"10%")=>"10",(718,"10%-c")=>"10-power-construct",(718,"50%-c")=>"50-power-construct",
            (20,"large")=>"totem-alola",
            (105 or 735 or 738 or 743 or 752 or 754 or 758 or 777 or 784,"large")=>"totem",
            (741,"pa’u")=>"pau",(744,"dusk")=>"own-tempo",
            (778,"large")=>"totem-disguised",(778,"*busted")=>"totem-busted",
            (774,_) when key.StartsWith("m-")=>key[2..]+"-meteor",
            (774,_) when key.StartsWith("c-")=>key[2..],
            // Cosmetic forms with identical fronts.
            (414,"sandy" or "trash") when visualAliases=>"plant",
            (664 or 665,_) when visualAliases && Patterns.Contains(key)=>"icy-snow",
            // Historical numeric observations from older archives. Only species
            // whose supported contexts agree are listed.
            (735 or 738 or 743 or 752 or 754 or 758 or 777 or 784,"1")=>"totem",
            (20,"2")=>"totem-alola",(105,"2")=>"totem",
            (778,"2")=>"totem-disguised",(778,"3")=>"totem-busted",
            _=>key
        };
    }
    static readonly HashSet<string> Patterns=[
        "polar","tundra","continental","garden","elegant","meadow","modern","marine",
        "archipelago","high-plains","sandstorm","river","monsoon","savanna","sun","ocean","jungle","fancy","poké-ball","poke-ball"
    ];
}
