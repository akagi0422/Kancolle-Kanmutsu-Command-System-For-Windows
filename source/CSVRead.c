#include "CSVRead.h"
#include "FileSet.h"

// 内存分配失败时用来顶替的空串
// 是个静态数组 不属于堆 千万别拿去 free
static char CSV_EMPTY_CELL[1] = "";

// 注意内存归属 每次运行只读一次 CSV
// 这些格子活到进程结束 系统统一回收 所以全文件没有一处 free
// 以后真要加「重新读取」 必须先补 CSVFree 否则每次重读漏一整份
int CSVRead() {
	if(access(csv_path, F_OK) != 0) {
        printf("\033[31m文件不存在: %s\033[0m\n", csv_path);
        return 1;
    }
    // 打开文件
    FILE *file = fopen(csv_path, "r");
    if(file == NULL) {
        printf("\033[33mCSVRead 打开文件 文件打开失败\033[0m\n");
        return 1;
    }

    // 初始化二维数组指针为 NULL
    for(int i = 0; i < MAX_ROWS; i++) {
        for(int j = 0; j < MAX_CLOS; j++) {
            CSVData[i][j] = NULL;
        }
    }

    // 逐行读取文件相关变量
    char CSV_Line_Buffer[4096];
    char *CSV_Divid_Part;
    int i = 0;  // 行计数器
    // long Line_Char_Num = 0; // 如果不需要可以移除

    // 逐行读取文件
    while(fgets(CSV_Line_Buffer, sizeof(CSV_Line_Buffer), file) != NULL && i < MAX_ROWS) {
        // 移除换行符和回车符（Windows换行符是\r\n）
        CSV_Line_Buffer[strcspn(CSV_Line_Buffer, "\n")] = '\0';
        CSV_Line_Buffer[strcspn(CSV_Line_Buffer, "\r")] = '\0';
        
        // 拆分第一列数据
        CSV_Divid_Part = strtok(CSV_Line_Buffer, ",");
        int j = 0;  // 每行都从第0列开始
        
        // 写入每行数据
        while(CSV_Divid_Part != NULL && j < MAX_CLOS) {
            // 分配内存
            CSVData[i][j] = malloc(strlen(CSV_Divid_Part) + 1);
            if(CSVData[i][j] != NULL) {
                strcpy(CSVData[i][j], CSV_Divid_Part);
            } else {
                // 分配失败不能留 NULL 后面 CSVUsefulDataPick 会直接 strcpy 崩
                // 退化成空串 这一格按空字段处理 其余照常
                CSVData[i][j] = CSV_EMPTY_CELL;
                printf("\033[33m第%d 行 %d 列数据分配内存失败\033[0m\n", i, j);
            }
            
            // 拆分下一列
            CSV_Divid_Part = strtok(NULL, ",");
            j++;
        }
        
        i++; // 行计数+1
    }

    // 关闭文件
    // 数据这时已经全部读进内存 关不关得上都不影响使用
    // 后续怎么走由 main 决定 所以这里只提示 不再返回失败
    if(fclose(file) != 0) {
        printf("\033[33mCSVRead 关闭文件 文件关闭失败 数据已读入 继续\033[0m\n");
    }
    
    return 0;
}
