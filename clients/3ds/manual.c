#include "manual.h"
#include <mbedtls/bignum.h>
#include <mbedtls/sha256.h>
#include <mbedtls/platform_util.h>
#include <string.h>

// SRP-6a, RFC 5054 group 2048, SHA-256. Confirm the derived key through
// the same two authenticated messages used for optical pairing.
static const char group[]="AC6BDB41324A9A9BF166DE5E1389582FAF72B6651987EE07FC3192943DB56050A37329CBB4A099ED8193E0757767A13DD52312AB4B03310DCD7F48A9DA04FD50E8083969EDB767B0CF6095179A163AB3661A05FBD5FAAAE82918A9962F0B93B855F97993EC975EEAA80D740ADBF4FF747359D041D5C33EA71D281E446B14773BCA97B43A23FB801676BD207A436C6481F1D2B9078717461A5B9D32E688F87748544523B524B0D57D5EA77A2775D2ECFA032CFBDBF52FB3786160279004E57AE6AF874E7303CE53299CCC041C7BC308D82A5698F3A8D0C38271AE35F8E9DBFBB694B5C803D89F7AE435DE236D525F54759B65E372FCD68EF20FA7111F9E4AFF73";
#define CHECK(call) do { if((call)!=0)goto cleanup; }while(0)
int manualKey(const char pin[7],const uint8_t random[32],LinkPost post,uint8_t key[16]){
    enum {N,G,a,A,B,k,x,u,S,tmp,rr,count};
    mbedtls_mpi v[count];
    for(int i=0;i<count;i++)mbedtls_mpi_init(&v[i]);
    uint8_t pair[512]={0},reply[272],hash[32],password[15]="Dexarium:",saltHash[48];
    int status=400;
    CHECK(mbedtls_mpi_read_string(&v[N],16,group));
    CHECK(mbedtls_mpi_lset(&v[G],2));
    CHECK(mbedtls_mpi_read_binary(&v[a],random,32));
    CHECK(mbedtls_mpi_add_int(&v[a],&v[a],1));
    CHECK(mbedtls_mpi_exp_mod(&v[A],&v[G],&v[a],&v[N],&v[rr]));
    CHECK(mbedtls_mpi_write_binary(&v[A],pair,256));
    status=post("manual",pair,256,reply,sizeof reply);
    if(status!=200)goto cleanup;
    status=400;
    CHECK(mbedtls_mpi_read_binary(&v[B],reply+16,256));
    if(mbedtls_mpi_cmp_int(&v[B],0)<=0 || mbedtls_mpi_cmp_mpi(&v[B],&v[N])>=0)goto cleanup;
    memcpy(pair+256,reply+16,256);
    CHECK(mbedtls_sha256(pair,512,hash,0));
    CHECK(mbedtls_mpi_read_binary(&v[u],hash,32));
    if(mbedtls_mpi_cmp_int(&v[u],0)==0)goto cleanup;
    CHECK(mbedtls_mpi_write_binary(&v[N],pair,256));
    CHECK(mbedtls_mpi_write_binary(&v[G],pair+256,256));
    CHECK(mbedtls_sha256(pair,512,hash,0));
    CHECK(mbedtls_mpi_read_binary(&v[k],hash,32));
    memcpy(password+9,pin,6);
    memcpy(saltHash,reply,16);
    CHECK(mbedtls_sha256(password,sizeof password,saltHash+16,0));
    CHECK(mbedtls_sha256(saltHash,sizeof saltHash,hash,0));
    CHECK(mbedtls_mpi_read_binary(&v[x],hash,32));
    CHECK(mbedtls_mpi_exp_mod(&v[tmp],&v[G],&v[x],&v[N],&v[rr]));
    CHECK(mbedtls_mpi_mul_mpi(&v[tmp],&v[tmp],&v[k]));
    CHECK(mbedtls_mpi_sub_mpi(&v[tmp],&v[B],&v[tmp]));
    CHECK(mbedtls_mpi_mod_mpi(&v[tmp],&v[tmp],&v[N]));
    if(mbedtls_mpi_cmp_int(&v[tmp],0)==0)goto cleanup;
    CHECK(mbedtls_mpi_mul_mpi(&v[u],&v[u],&v[x]));
    CHECK(mbedtls_mpi_add_mpi(&v[u],&v[u],&v[a]));
    CHECK(mbedtls_mpi_exp_mod(&v[S],&v[tmp],&v[u],&v[N],&v[rr]));
    CHECK(mbedtls_mpi_write_binary(&v[S],pair,256));
    CHECK(mbedtls_sha256(pair,256,hash,0));
    memcpy(key,hash,16);
    status=200;
cleanup:
    for(int i=0;i<count;i++)mbedtls_mpi_free(&v[i]);
    mbedtls_platform_zeroize(pair,sizeof pair);
    mbedtls_platform_zeroize(password,sizeof password);
    mbedtls_platform_zeroize(saltHash,sizeof saltHash);
    mbedtls_platform_zeroize(hash,sizeof hash);
    return status;
}
